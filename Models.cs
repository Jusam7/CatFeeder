using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace CatFeeder {
 public class User { public int Id; public string Login; public string Salt; public string Hash; public bool Admin; public DateTime? LocalClock; public int LocalSpeed; }
 public class Cat { public bool Archived; public int Id; public int OwnerId; public string Name; public decimal DailyNorm;
  public string Rhythm="Равномерный";
  public decimal Appetite(DateTime start,DateTime end) {
   // Caller splits at midnight. Both 12-hour periods share a single daily norm.
   var morning=start.Date.AddHours(8);
   var evening=start.Date.AddHours(20);
   var left=start>morning?start:morning;
   var right=end<evening?end:evening;
   decimal dayTicks=right>left?(right-left).Ticks:0;
   decimal ticks=(end-start).Ticks;
   decimal bias=Rhythm=="Дневной"?0.5m:Rhythm=="Ночной"?-0.5m:0;
   return DailyNorm*(ticks+bias*(2*dayTicks-ticks))/TimeSpan.TicksPerDay;
  }
 }
 public class Feeder {
  public bool Archived;
  public List<int> Guests=new List<int>();
  [ScriptIgnore] public bool Offline {get{return Fault=="Потеря связи";}}
  [ScriptIgnore] public string Measurement {get{return Kind=="Дозатор"?"Оценка":"Весы";}}
  public int Id; public int OwnerId; public int CatId; public string Name; public string Tags=""; public string Kind;
  public decimal Capacity=1000; public decimal Tank; public decimal Bowl; public decimal Dose=10; public decimal Rate=5;
  public decimal Battery=100, Wear, BowlCapacity=200;
  public bool RandomFaults;
  public string Fault="Нет"; public decimal JamAfter=10;
 }
 public class Slot { public int Minute; public decimal Portion; }
 public class Schedule {
  public bool Paused;
  public int Days=127;
  public bool Runs(DateTime day) {
   return !Paused && day.Date>=Start.Date && day.Date<=End.Date && (Days & (1<<(((int)day.DayOfWeek+6)%7)))!=0;
  }
  public int Id; public int OwnerId; public string Name; public DateTime Start; public DateTime End; public List<int> Feeders=new List<int>(); public List<Slot> Slots=new List<Slot>(); }
 public class Meal { public bool Pending; public int Id; public int FeederId; public int CatId; public DateTime Time; public string Source; public decimal Plan; public decimal Given; public string Key; }
 public class Attempt { public int Id; public int MealId; public DateTime Time; public decimal Requested; public decimal Given; public string Result; }
 public class Eating { public bool Pending; public int CatId; public int FeederId; public DateTime Time; public decimal Grams; }
 public class Log { public bool Pending; public DateTime Time; public int OwnerId; public int FeederId; public string Actor; public string Text; }
 public class Notice { public bool Pending; public int Id; public int FeederId; public int MealId; public DateTime Time; public string Text; public bool Seen,Closed,Resolved; public string Category; }
 public class State {
  // Independent sequences. Legacy files keep all existing IDs and references.
  public Dictionary<string,int> LastIds=new Dictionary<string,int>();
  public int Allocate<T>(List<T> rows,Func<T,int> id) {
   string key=typeof(T).Name;
   int last;
   if(!LastIds.TryGetValue(key,out last))last=rows.Select(id).DefaultIfEmpty().Max();
   return LastIds[key]=checked(last+1);
  }
  public DateTime Clock=DateTime.Today.AddHours(7); public int Speed=60;
  public List<User> Users=new List<User>(); public List<Cat> Cats=new List<Cat>(); public List<Feeder> Feeders=new List<Feeder>();
  public List<Schedule> Schedules=new List<Schedule>(); public List<Meal> Meals=new List<Meal>(); public List<Attempt> Attempts=new List<Attempt>();
  public List<Eating> Eating=new List<Eating>(); public List<Log> Logs=new List<Log>(); public List<Notice> Notices=new List<Notice>();
 }
 public static class Passwords {
  public static void Set(User u,string password) { byte[] salt=new byte[16]; using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(salt); u.Salt=Convert.ToBase64String(salt); u.Hash=Hash(password,u.Salt); }
  static string Hash(string p,string s) { using(var d=new Rfc2898DeriveBytes(p,Convert.FromBase64String(s),100000)) return Convert.ToBase64String(d.GetBytes(32)); }
  public static bool Check(User u,string p) { var a=Convert.FromBase64String(u.Hash); var b=Convert.FromBase64String(Hash(p,u.Salt)); int x=0; for(int i=0;i<a.Length;i++) x|=a[i]^b[i]; return x==0; }
 }
 public static class Storage {
  public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength=int.MaxValue, RecursionLimit=100 }; }
  public static void Save(State s,string path) { Directory.CreateDirectory(Path.GetDirectoryName(path)); string temp=path+".tmp"; File.WriteAllText(temp,Json().Serialize(s),Encoding.UTF8); if(File.Exists(path)) File.Replace(temp,path,path+".bak"); else File.Move(temp,path); }
  public static State Load(string path) {
   var s=Json().Deserialize<State>(File.ReadAllText(path,Encoding.UTF8));
   // JavaScriptSerializer reads /Date(...)/ as UTC. Model time is local wall time.
   s.Clock=s.Clock.ToLocalTime();
   foreach(var u in s.Users) if(u.LocalClock.HasValue)u.LocalClock=u.LocalClock.Value.ToLocalTime();
   foreach(var n in s.Notices.Where(x=>x.Resolved && x.MealId!=0))
    if(s.Meals.Any(m=>m.Id==n.MealId && m.Given<m.Plan)){n.Seen=true;n.Resolved=false;}
   foreach(var x in s.Schedules){x.Start=x.Start.ToLocalTime();x.End=x.End.ToLocalTime();}
   foreach(var x in s.Meals)x.Time=x.Time.ToLocalTime();foreach(var x in s.Attempts)x.Time=x.Time.ToLocalTime();
   foreach(var x in s.Eating)x.Time=x.Time.ToLocalTime();foreach(var x in s.Logs)x.Time=x.Time.ToLocalTime();foreach(var x in s.Notices)x.Time=x.Time.ToLocalTime();
   // A previous version allowed an unlimited bowl. Keep all existing food.
   foreach(var f in s.Feeders) if(f.Kind=="Дозатор" && f.Fault=="Ошибка датчика") f.Fault="Нет";
   foreach(var f in s.Feeders) f.BowlCapacity=Math.Max(f.BowlCapacity,Math.Ceiling(f.Bowl));
   return s;
  }
 }
 public class Engine {
  public State S; public Engine(State s) { S=s; }
  User active;
  public void Activate(User user) {
   if(!S.Users.Contains(user))throw new InvalidOperationException("Неизвестный пользователь.");
   foreach(var u in S.Users.Where(x=>!x.LocalClock.HasValue)){u.LocalClock=S.Clock;u.LocalSpeed=S.Speed;}
   active=user;
   S.Clock=user.LocalClock.Value;S.Speed=user.LocalSpeed>0?user.LocalSpeed:60;
  }
  public void SetSpeed(int speed) {
   if(active==null||active.Admin||!new[]{1,60,720,3600}.Contains(speed))throw new ArgumentException("Недоступная скорость.");
   active.LocalSpeed=S.Speed=speed;
  }
  public DateTime Now(int owner) {
   if(active==null||active.Id==owner)return S.Clock;
   var u=S.Users.FirstOrDefault(x=>x.Id==owner);
   return u==null?S.Clock:u.LocalClock??S.Clock;
  }
  public static void Connected(Feeder f) {
   if(f.Offline)throw new InvalidOperationException("Нет связи. Сохранённое расписание работает автономно. Восстановите связь в симуляции.");
  }
  public void Share(User u,Feeder f,string login,bool grant) {
   Own(u,f);
   var guest=S.Users.SingleOrDefault(x=>!x.Admin && x!=u && string.Equals(x.Login,login.Trim(),StringComparison.OrdinalIgnoreCase));
   if(guest==null)throw new ArgumentException("Укажите логин другого владельца.");
   if(grant && !f.Guests.Contains(guest.Id))f.Guests.Add(guest.Id);
   if(!grant)f.Guests.Remove(guest.Id);
   Record(u,f.OwnerId,f.Id,(grant?"Открыт доступ: ":"Отозван доступ: ")+guest.Login);
  }
  public void Detach(User u,Feeder f,bool archive) {Detach(u,f,archive,u);}
  void Detach(User u,Feeder f,bool archive,User actor) {
   Own(u,f);Connected(f);
   if(!archive && f.Bowl>0)throw new ArgumentException("Сначала освободите миску.");
   foreach(var plan in S.Schedules)plan.Feeders.RemoveAll(x=>x==f.Id);
   f.CatId=0;f.Archived=archive;
   if(archive){f.Guests.Clear();foreach(var n in S.Notices.Where(x=>x.FeederId==f.Id && !x.Resolved))n.Closed=true;}
   Record(actor,u.Id,f.Id,archive?"Устройство в архиве: "+f.Name:"Кот отвязан, расписания сняты");
  }
  public Feeder Transfer(User admin,Feeder f,User recipient) {
   Admin(admin);Connected(f);
   if(f.Archived || f.Bowl>0 || !S.Users.Contains(recipient) || recipient.Admin || recipient.Id==f.OwnerId)
    throw new ArgumentException("Для передачи выберите другого владельца и дождитесь пустой миски.");
   var old=S.Users.Single(x=>x.Id==f.OwnerId);
   // Новый идентификатор отделяет историю прежнего владельца от нового.
   var device=new Feeder {Id=S.Allocate(S.Feeders,x=>x.Id),OwnerId=recipient.Id,Name=f.Name,Kind=f.Kind,Capacity=f.Capacity,
    Tank=f.Tank,BowlCapacity=f.BowlCapacity,Dose=f.Dose,Rate=f.Rate,Battery=f.Battery,Wear=f.Wear,Fault=f.Fault,JamAfter=f.JamAfter};
   Detach(old,f,true,admin);f.Tank=0;S.Feeders.Add(device);
   Record(admin,recipient.Id,device.Id,"Передана кормушка "+device.Name);
   Supply(device);return device;
  }
  public void ArchiveCat(User u,Cat cat) {
   if(u.Admin||u.Id!=cat.OwnerId || S.Feeders.Any(x=>x.CatId==cat.Id))throw new ArgumentException("Сначала отвяжите кота от всех кормушек.");
   cat.Archived=true;Record(u,u.Id,0,"Профиль в архиве: "+cat.Name);
  }
  public void ReadNotice(User u,Notice n,bool close) {
   var f=S.Feeders.Single(x=>x.Id==n.FeederId);Own(u,f);
   n.Seen=true;if(close && !n.Resolved)n.Closed=true;
   Record(u,u.Id,f.Id,(close?"Закрыто":"Просмотрено")+" уведомление: "+n.Text);
  }
  void Sync(Feeder f) {
   foreach(var m in S.Meals.Where(x=>x.FeederId==f.Id))m.Pending=false;
   foreach(var n in S.Notices.Where(x=>x.FeederId==f.Id))n.Pending=false;
   foreach(var e in S.Eating.Where(x=>x.FeederId==f.Id))e.Pending=false;
   foreach(var l in S.Logs.Where(x=>x.FeederId==f.Id))l.Pending=false;
   Record(null,f.OwnerId,f.Id,"Связь восстановлена, история синхронизирована");
  }
  void Supply(Feeder f) {
   var previous=S.Notices.LastOrDefault(x=>x.FeederId==f.Id && x.Category=="tank" && !x.Resolved);
   bool low=f.Tank<=f.Capacity/5 || (f.Kind=="Дозатор" && f.Tank<f.Dose);
   if(!low){if(previous!=null)previous.Resolved=true;return;}
   string text=f.Tank<=0?"Бак пуст":"Мало корма";
   if(previous!=null && previous.Text==text)return;
   if(previous!=null)previous.Resolved=true;
   S.Notices.Add(new Notice{Id=S.Allocate(S.Notices,x=>x.Id),Category="tank",Pending=f.Offline,FeederId=f.Id,Time=Now(f.OwnerId),Text=text});
  }
  public void Record(User u,int owner,int feeder,string text) { S.Logs.Add(new Log {Time=Now(owner),OwnerId=owner,FeederId=feeder,Actor=u==null?"Система":u.Login,Text=text}); }
  public void Own(User u,Feeder f) { if(u==null || u.Admin || f.Archived || f.OwnerId!=u.Id) throw new InvalidOperationException("Управление доступно только владельцу этой кормушки."); }
  public void Admin(User u) { if(u==null || !u.Admin) throw new InvalidOperationException("Требуются права администратора."); }
  public User Register(User actor,string login,string password,bool admin) {
   if(S.Users.Count==0 && !admin) throw new InvalidOperationException("Сначала создайте администратора.");
   if(S.Users.Count>0 && (admin || actor!=null)) Admin(actor);
   login=login.Trim();
   if(login.Length<3 || password.Length<6) throw new ArgumentException("Логин: минимум 3 символа. Пароль: минимум 6 символов.");
   if(S.Users.Any(x=>string.Equals(x.Login,login,StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("Логин уже существует.");
   var u=new User {Id=S.Allocate(S.Users,x=>x.Id),Login=login,Admin=admin}; Passwords.Set(u,password); S.Users.Add(u); Record(actor??u,u.Id,0,"Создан пользователь "+login); return u;
  }
  public Feeder AddFeeder(User actor,int owner,string name,string kind) {
   if(actor==null || !S.Users.Contains(actor) || (!actor.Admin && actor.Id!=owner))
    throw new InvalidOperationException("Можно добавлять кормушки только для себя.");
   if(kind!="Дозатор" && kind!="Весы и винт") throw new ArgumentException("Выберите тип кормушки.");
   if(!S.Users.Any(x=>x.Id==owner&&!x.Admin)) throw new ArgumentException("Выберите владельца."); if(string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Укажите название."); var f=new Feeder {Id=S.Allocate(S.Feeders,x=>x.Id),OwnerId=owner,Name=name.Trim(),Kind=kind}; S.Feeders.Add(f); Record(actor,owner,f.Id,"Добавлена кормушка "+name); return f; }
  public void ConfigureFeeder(User actor,Feeder f,string name,int catId,string tags,decimal capacity,decimal dose,decimal rate,decimal? bowlCapacity=null) {
   Own(actor,f);Connected(f);
   if(string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Укажите название.");
   if(capacity<=0 || capacity<f.Tank) throw new ArgumentException("Вместимость должна вмещать текущий остаток в баке.");
   if(!S.Cats.Any(c=>!c.Archived&&c.Id==catId&&c.OwnerId==actor.Id)) throw new ArgumentException("Выберите своего кота.");
   if(f.CatId!=0 && catId!=f.CatId && S.Schedules.Any(x=>x.Feeders.Contains(f.Id)))throw new ArgumentException("Сначала отвяжите прежнего кота, чтобы его расписания не перешли новому.");
   if(catId!=f.CatId&&f.Bowl>0) throw new ArgumentException("Сменить кота можно после опустошения миски.");
   decimal limit=bowlCapacity??f.BowlCapacity;
   if(limit<=0 || limit<f.Bowl || (f.Kind=="Дозатор" && limit<dose))
    throw new ArgumentException("Миска должна вмещать текущий остаток и хотя бы одну дозу.");
   if(dose<=0||rate<=0) throw new ArgumentException("Доза и скорость подачи должны быть положительными.");
   bool fixedDose=f.Kind=="Дозатор";
   if(fixedDose&&dose>capacity) throw new ArgumentException("Фиксированная доза должна помещаться в бак.");
   foreach(var schedule in S.Schedules.Where(s=>s.Feeders.Contains(f.Id))) {
    if(schedule.Slots.Any(slot=>slot.Portion>capacity||(fixedDose&&slot.Portion%dose!=0)))
     throw new ArgumentException("Настройки несовместимы с порциями в расписании «"+schedule.Name+"».");
   }
   f.BowlCapacity=limit; f.Name=name.Trim();f.CatId=catId;f.Tags=tags;f.Capacity=capacity;f.Dose=dose;f.Rate=rate;
   Supply(f);Record(actor,actor.Id,f.Id,"Изменены настройки кормушки");
  }
  public void Refill(User u,Feeder f,decimal grams) { Own(u,f); if(grams<=0 || f.Tank+grams>f.Capacity) throw new ArgumentException("Количество должно быть положительным и помещаться в бак."); f.Tank+=grams; Supply(f); Record(u,f.OwnerId,f.Id,"Пополнение бака: "+grams+" г"); }
  public void Fault(User u,Feeder f,string fault) { Own(u,f);
   if(fault=="Ошибка датчика" && f.Kind!="Весы и винт") throw new ArgumentException("У дозатора нет весов.");
   bool offline=f.Offline;f.Fault=fault;if(offline&&!f.Offline)Sync(f); Record(u,f.OwnerId,f.Id,"Состояние неисправности: "+fault); }
  public void ValidatePortion(Feeder f,decimal p) { if(p<1 || p>f.Capacity) throw new ArgumentException("Порция должна быть от 1 до вместимости бака."); if(f.Kind=="Дозатор" && p%f.Dose!=0) throw new ArgumentException("Порция дозатора должна быть кратна "+f.Dose+" г."); }
  public Meal Feed(User u,Feeder f,decimal grams) {
   if(u==null||u.Admin||f.Archived||(!f.Guests.Contains(u.Id)&&u.Id!=f.OwnerId))throw new InvalidOperationException("Нет доступа к кормлению.");
   ValidatePortion(f,grams); if(f.CatId==0) throw new ArgumentException("Сначала привяжите профиль кота."); CheckPortion(f,grams);return CreateMeal(u,f,grams,"Вручную",null); }
  Meal CreateMeal(User u,Feeder f,decimal grams,string source,string key) {
   var m=new Meal {Id=S.Allocate(S.Meals,x=>x.Id),FeederId=f.Id,CatId=f.CatId,Time=Now(f.OwnerId),Plan=grams,Source=source,Key=key}; S.Meals.Add(m); Deliver(u,f,m,grams); return m;
  }
  public Feeder CheckRetry(User u,Meal m) { var f=S.Feeders.Single(x=>x.Id==m.FeederId); Own(u,f);Connected(f);
   if(m.Time.Date!=Now(f.OwnerId).Date || S.Meals.Any(x=>x.CatId==m.CatId && x.Id>m.Id && x.Key!=null))
    throw new ArgumentException("Повтор доступен только в день кормления до следующего планового приёма пищи этого кота.");
   if(m.Plan<=m.Given) throw new ArgumentException("Порция уже выдана полностью."); if(f.CatId!=m.CatId) throw new ArgumentException("Кормушка уже назначена другому коту."); if(f.Kind=="Дозатор" && (m.Plan-m.Given)%f.Dose!=0) throw new ArgumentException("Остаток не кратен текущей дозе. Измените дозу в настройках.");
   return f;
  }
  public void Retry(User u,Meal m) {
   var f=CheckRetry(u,m);
   CheckPortion(f,m.Plan-m.Given);Deliver(u,f,m,m.Plan-m.Given); }
  public void Service(User user,Feeder f,bool charge,bool repair) {
   Own(user,f);
   if(charge) { f.Battery=100; Record(user,f.OwnerId,f.Id,"Аккумулятор заряжен до 100 %"); }
   if(repair) {
    f.Wear=0; if(f.Fault=="Заклинивание" || f.Fault=="Ошибка датчика")f.Fault="Нет";
    Record(user,f.OwnerId,f.Id,"Механизм обслужен");
   }
  }
  readonly Random random=new Random();
  internal Func<double> FaultRoll;
  void CheckFailure(Feeder f) {
   if(!f.RandomFaults || f.Fault!="Нет" || f.Battery<=0 || f.Wear>=100 ||
      f.Tank<=0 || f.Bowl>=f.BowlCapacity || f.CatId==0) return;
   double roll=FaultRoll==null?random.NextDouble():FaultRoll();
   double chance=0.01+0.19*(double)f.Wear/100;
   if(roll>=chance)return;
   f.Fault=f.Kind=="Дозатор" || roll<chance/2?"Потеря связи":"Ошибка датчика";
   Record(null,f.OwnerId,f.Id,"Случайная неисправность — "+f.Fault);
  }
  void Deliver(User u,Feeder f,Meal m,decimal wanted) {
   decimal given=0; string reason="Успешно";
   CheckFailure(f);
   bool pending=f.Offline && u==null;
   m.Pending=pending;
   int firstLog=S.Logs.Count;
   if(f.Battery<=0)reason="Аккумулятор разряжен";
   else if(f.Wear>=100)reason="Требуется обслуживание";
   else if((f.Offline && u!=null) || f.Fault=="Ошибка датчика") reason=f.Fault;
   else if(f.CatId==0) reason="Нет профиля кота";
   else if(f.Tank<=0) reason="Пустой бак";
   else {
    given=Math.Min(wanted,f.Tank);
    if(f.BowlCapacity-f.Bowl<given) { given=Math.Max(0,f.BowlCapacity-f.Bowl); reason="Мало места в миске"; }
    if(f.Battery*20<given) { given=f.Battery*20; reason="Недостаточно заряда"; }
    if((100-f.Wear)*100<given) { given=(100-f.Wear)*100; reason="Требуется обслуживание"; }
    if(f.Fault=="Заклинивание" && f.JamAfter<given) { given=f.JamAfter; reason="Заклинивание"; }
    if(f.Kind=="Дозатор") given=Math.Floor(given/f.Dose)*f.Dose;
    if(given<wanted && reason=="Успешно") reason="Недостаточно корма для полной порции";
    f.Battery=Math.Max(0,f.Battery-given/20m);
    f.Wear=Math.Min(100,f.Wear+given/100m);
    f.Tank-=given; f.Bowl+=given; m.Given+=given;
    if(f.Tank==0) Record(u,f.OwnerId,f.Id,"Датчик бака: бак пуст");
   }
   S.Attempts.Add(new Attempt {Id=S.Allocate(S.Attempts,x=>x.Id),MealId=m.Id,Time=Now(f.OwnerId),Requested=wanted,Given=given,Result=reason});
   string detail="Кормление: выдано "+given+" из "+wanted+" г; "+reason;
   if(f.Kind!="Дозатор" && given>0) detail+="; расчётное время мотора "+(given/f.Rate).ToString("0.##")+" с";
   Record(u,f.OwnerId,f.Id,detail);
   if(given>0 || f.Tank<=0)Supply(f);
   for(int i=firstLog;i<S.Logs.Count;i++)S.Logs[i].Pending=pending;
   if(m.Given<m.Plan) {
    var notice=S.Notices.LastOrDefault(x=>x.MealId==m.Id && !x.Closed && !x.Resolved);
    if(notice==null){notice=new Notice{Id=S.Allocate(S.Notices,x=>x.Id),FeederId=f.Id,MealId=m.Id};S.Notices.Add(notice);}
    notice.Pending=pending;notice.Seen=false;notice.Time=Now(f.OwnerId);
    notice.Text=reason+"; недодано "+(m.Plan-m.Given)+" г";
   }
   else foreach(var n in S.Notices.Where(x=>x.MealId==m.Id)) n.Resolved=true;
  }
  public void Advance(int seconds) {
   if(active!=null && active.Admin)throw new InvalidOperationException("Выберите владельца.");
   if(active==null && S.Users.Any(x=>!x.Admin)) {
    if(S.Users.Count(x=>!x.Admin)>1)throw new InvalidOperationException("Выберите владельца.");
    Activate(S.Users.Single(x=>!x.Admin));
   }
   if(seconds<1 || seconds>86400) throw new ArgumentException("Шаг симуляции: 1–86400 секунд.");
   DateTime end=S.Clock.AddSeconds(seconds);
   var events=new List<Tuple<DateTime,Schedule,int,Slot>>();
   foreach(var sc in S.Schedules.Where(x=>active==null||x.OwnerId==active.Id)) for(var day=S.Clock.Date;day<=end.Date;day=day.AddDays(1)) {
    if(!sc.Runs(day)) continue;
    foreach(var slot in sc.Slots) { var t=day.AddMinutes(slot.Minute); if(t<=S.Clock || t>end) continue; foreach(var id in sc.Feeders) events.Add(Tuple.Create(t,sc,id,slot)); }
   }
   foreach(var ev in events.OrderBy(x=>x.Item1).ThenBy(x=>x.Item2.Id)) {
    EatUntil(ev.Item1); var f=S.Feeders.SingleOrDefault(x=>x.Id==ev.Item3); if(f==null || f.Archived || (active!=null && f.OwnerId!=active.Id)) continue;
    string key=ev.Item2.Id+"/"+f.Id+"/"+ev.Item1.ToString("yyyyMMddHHmm");
    if(!S.Meals.Any(x=>x.Key!=null && x.FeederId==f.Id && x.Time==ev.Item1))
     CreateMeal(null,f,ev.Item4.Portion,"Расписание: "+ev.Item2.Name,key);
    else Record(null,f.OwnerId,f.Id,"Совпадение расписаний: повторная выдача отменена ("+ev.Item2.Name+")");
   }
   EatUntil(end);if(active!=null)active.LocalClock=S.Clock;
  }
  void EatUntil(DateTime end) {
   while(S.Clock<end) { DateTime next=S.Clock.Date.AddDays(1); if(next>end) next=end;
    foreach(var cat in S.Cats.Where(x=>!x.Archived && (active==null||x.OwnerId==active.Id))) { decimal appetite=cat.Appetite(S.Clock,next); foreach(var f in S.Feeders.Where(x=>!x.Archived && x.CatId==cat.Id && x.OwnerId==cat.OwnerId).OrderBy(x=>x.Id)) { decimal eaten=Math.Min(f.Bowl,appetite); if(eaten>0) { f.Bowl-=eaten; appetite-=eaten; S.Eating.Add(new Eating {Pending=f.Offline,CatId=cat.Id,FeederId=f.Id,Time=next.AddTicks(-1),Grams=eaten});S.Logs.Add(new Log{Pending=f.Offline,Time=next.AddTicks(-1),OwnerId=f.OwnerId,FeederId=f.Id,Actor="Система",Text="Кот "+cat.Name+" съел "+eaten.ToString("0.###")+" г; в миске "+f.Bowl.ToString("0.###")+" г"}); } } }
    // 0.36 percentage points per simulated hour, independent of the timer step.
    foreach(var f in S.Feeders.Where(x=>!x.Archived && (active==null||x.OwnerId==active.Id))) {
     decimal previous=f.Battery;
     f.Battery=Math.Max(0,previous-(next-S.Clock).Ticks/100000000000m);
     if(previous>0 && f.Battery==0) S.Logs.Add(new Log{Pending=f.Offline,Time=next,OwnerId=f.OwnerId,FeederId=f.Id,Actor="Система",Text="Аккумулятор разряжен"});
    }
    S.Clock=next;
   }
  }
  public Func<string,bool> ConfirmLimit;
  public decimal Issued(int cat,DateTime day,bool syncedOnly=false) {
   var ids=new HashSet<int>(S.Meals.Where(m=>m.CatId==cat && (!syncedOnly||!m.Pending)).Select(m=>m.Id));
   return S.Attempts.Where(a=>ids.Contains(a.MealId)&&a.Time.Date==day.Date).Sum(a=>a.Given);
  }
  decimal Portions(Schedule plan,int cat,DateTime day,bool remaining) {
   if(!plan.Runs(day))return 0;
   int count=S.Feeders.Count(f=>f.CatId==cat && !f.Archived && plan.Feeders.Contains(f.Id));
   return count*plan.Slots.Where(x=>!remaining || day.Date.AddMinutes(x.Minute)>Now(plan.OwnerId)).Sum(x=>x.Portion);
  }
  public decimal Planned(int cat,DateTime day) {return S.Schedules.Sum(x=>Portions(x,cat,day,false));}
  void Limit(Cat cat,DateTime day,decimal total) {
   if(total>cat.DailyNorm && ConfirmLimit!=null && !ConfirmLimit(cat.Name+" · "+day.ToString("dd.MM.yyyy")+
    ". С учётом всех кормушек получится "+total+" г при норме "+cat.DailyNorm+" г. Продолжить?"))
    throw new ArgumentException("Изменение отменено.");
  }
  void CheckPortion(Feeder f,decimal grams) {
   var cat=S.Cats.FirstOrDefault(x=>x.Id==f.CatId);if(cat==null)return;
   var day=Now(f.OwnerId).Date;
   Limit(cat,day,Issued(cat.Id,day)+grams+S.Schedules.Sum(x=>Portions(x,cat.Id,day,true)));
  }
  // Достаточно проверить первую неделю каждого интервала с неизменным набором планов.
  public void CheckPlans(User actor,Schedule sc) {
   var old=S.Schedules.FirstOrDefault(x=>x.Id==sc.Id);
   if(old!=null && old.OwnerId!=actor.Id)throw new ArgumentException("Чужое расписание.");
   foreach(var f in S.Feeders.Where(f=>sc.Feeders.Contains(f.Id)||old!=null&&old.Feeders.Contains(f.Id)))Connected(f);
   if(sc.Paused||sc.Feeders.Count==0)return;
   var others=S.Schedules.Where(x=>x.Id!=sc.Id && !x.Paused && x.OwnerId==actor.Id && x.End.Date>=sc.Start.Date && x.Start.Date<=sc.End.Date).ToList();
   foreach(var x in others) {
    if(!x.Feeders.Intersect(sc.Feeders).Any())continue;
    var start=x.Start.Date>sc.Start.Date?x.Start.Date:sc.Start.Date;
    if(!Enumerable.Range(0,7).Any(i=>x.Runs(start.AddDays(i))&&sc.Runs(start.AddDays(i))))continue;
    var same=x.Slots.FirstOrDefault(a=>sc.Slots.Any(b=>a.Minute==b.Minute));
    if(same!=null)throw new ArgumentException("Совпадение с расписанием «"+x.Name+"» в "+TimeSpan.FromMinutes(same.Minute).ToString(@"hh\:mm")+". Измените время или отключите другой план.");
   }
   if(ConfirmLimit==null)return;
   var today=Now(actor.Id).Date;
   var dates=others.Select(x=>x.Start.Date).Concat(new[]{sc.Start.Date,today,today.AddDays(1)}).Distinct()
    .Where(d=>d>=today && d>=sc.Start.Date && d<=sc.End.Date)
    .SelectMany(d=>Enumerable.Range(0,7).Select(i=>d.AddDays(i))).Distinct().Where(sc.Runs).ToList();
   foreach(var cat in S.Cats.Where(x=>S.Feeders.Any(f=>f.CatId==x.Id && sc.Feeders.Contains(f.Id)))) {
    var peak=dates.Select(d=>new {Day=d,Total=others.Concat(new[]{sc}).Sum(x=>Portions(x,cat.Id,d,d==today))+(d==today?Issued(cat.Id,d):0)}).OrderByDescending(x=>x.Total).FirstOrDefault();
    if(peak!=null)Limit(cat,peak.Day,peak.Total);
   }
  }
  public string Forecast(Feeder f) {
   if(f.Offline)return "Нет связи";
   if(f.Tank<=0)return "Бак пуст";
   var now=Now(f.OwnerId);decimal left=f.Tank;int count=0;
   var plans=S.Schedules.Where(x=>!x.Paused && x.Feeders.Contains(f.Id) && x.End.Date>=now.Date).ToList();
   if(plans.Count==0)return "Нет активного плана";
   for(int i=0;i<366;i++) {
    var day=now.Date.AddDays(i);
    foreach(var slot in plans.Where(x=>x.Runs(day)).SelectMany(x=>x.Slots).OrderBy(x=>x.Minute)) {
     var time=day.AddMinutes(slot.Minute);if(time<=now)continue;
     if(left<slot.Portion)return count+" полн. · не хватит "+time.ToString("dd.MM HH:mm");
     count++;left-=slot.Portion;
     if(left==0)return count+" полн. · конец "+time.ToString("dd.MM HH:mm");
    }
   }
   return count==0?"Нет выдач за 366 дней":"Хватит на "+count+" по плану (до 366 дней)";
  }
  public void SaveSchedule(User actor,Schedule sc,bool imported) {
   if(actor==null||!S.Users.Contains(actor))throw new InvalidOperationException("Войдите в систему.");
   if(actor.Admin) { if(!imported) throw new ArgumentException("Администратор может импортировать шаблон, но не назначать кормления."); sc.OwnerId=actor.Id; sc.Feeders.Clear(); }
   else { sc.OwnerId=actor.Id; foreach(int id in sc.Feeders) Own(actor,S.Feeders.Single(x=>x.Id==id)); }
   if(sc.End.Year>9998 || sc.Days<1 || sc.Days>127 || string.IsNullOrWhiteSpace(sc.Name)||sc.End.Date<sc.Start.Date||sc.Slots.Count==0) throw new ArgumentException("Проверьте название, даты и пункты расписания.");
   if(sc.Feeders.Distinct().Count()!=sc.Feeders.Count || sc.Slots.Any(x=>x==null||x.Minute<0||x.Minute>=1440||x.Portion<1||x.Portion>100000)||sc.Slots.GroupBy(x=>x.Minute).Any(g=>g.Count()>1)) throw new ArgumentException("Неверное время, порция или повторяющееся время.");
   foreach(int id in sc.Feeders) { var f=S.Feeders.Single(x=>x.Id==id); if(f.CatId==0) throw new ArgumentException("У каждой назначенной кормушки должен быть кот."); foreach(var slot in sc.Slots) ValidatePortion(f,slot.Portion); }
   CheckPlans(actor,sc);
   if(sc.Id==0) { sc.Id=S.Allocate(S.Schedules,x=>x.Id); S.Schedules.Add(sc); } else { var old=S.Schedules.Single(x=>x.Id==sc.Id); if(old.OwnerId!=actor.Id) throw new ArgumentException("Чужое расписание нельзя редактировать."); S.Schedules[S.Schedules.IndexOf(old)]=sc; }
   Record(actor,actor.Id,0,"Сохранено расписание: "+sc.Name);
  }
 }
}
