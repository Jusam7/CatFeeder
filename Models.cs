using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace CatFeeder {
 public class User { public int Id; public string Login; public string Salt; public string Hash; public bool Admin; }
 public class Cat { public int Id; public int OwnerId; public string Name; public decimal DailyNorm;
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
  public int Id; public int OwnerId; public int CatId; public string Name; public string Tags=""; public string Kind;
  public decimal Capacity=1000; public decimal Tank; public decimal Bowl; public decimal Dose=10; public decimal Rate=5;
  public decimal Battery=100, Wear, BowlCapacity=200;
  public bool RandomFaults;
  public string Fault="Нет"; public decimal JamAfter=10;
 }
 public class Slot { public int Minute; public decimal Portion; }
 public class Schedule { public int Id; public int OwnerId; public string Name; public DateTime Start; public DateTime End; public List<int> Feeders=new List<int>(); public List<Slot> Slots=new List<Slot>(); }
 public class Meal { public int Id; public int FeederId; public int CatId; public DateTime Time; public string Source; public decimal Plan; public decimal Given; public string Key; }
 public class Attempt { public int Id; public int MealId; public DateTime Time; public decimal Requested; public decimal Given; public string Result; }
 public class Eating { public int CatId; public int FeederId; public DateTime Time; public decimal Grams; }
 public class Log { public DateTime Time; public int OwnerId; public int FeederId; public string Actor; public string Text; }
 public class Notice { public int Id; public int FeederId; public int MealId; public DateTime Time; public string Text; public bool Resolved; }
 public class State {
  public int NextId=1; public DateTime Clock=DateTime.Today.AddHours(7); public int Speed=60;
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
   foreach(var x in s.Schedules){x.Start=x.Start.ToLocalTime();x.End=x.End.ToLocalTime();}
   foreach(var x in s.Meals)x.Time=x.Time.ToLocalTime();foreach(var x in s.Attempts)x.Time=x.Time.ToLocalTime();
   foreach(var x in s.Eating)x.Time=x.Time.ToLocalTime();foreach(var x in s.Logs)x.Time=x.Time.ToLocalTime();foreach(var x in s.Notices)x.Time=x.Time.ToLocalTime();
   // A previous version allowed an unlimited bowl. Keep all existing food.
   foreach(var f in s.Feeders) f.BowlCapacity=Math.Max(f.BowlCapacity,Math.Ceiling(f.Bowl));
   return s;
  }
 }
 public class Engine {
  public State S; public Engine(State s) { S=s; }
  public void Record(User u,int owner,int feeder,string text) { S.Logs.Add(new Log {Time=S.Clock,OwnerId=owner,FeederId=feeder,Actor=u==null?"Система":u.Login,Text=text}); }
  public void Own(User u,Feeder f) { if(u==null || u.Admin || f.OwnerId!=u.Id) throw new InvalidOperationException("Управление доступно только владельцу этой кормушки."); }
  public void Admin(User u) { if(u==null || !u.Admin) throw new InvalidOperationException("Требуются права администратора."); }
  public User Register(User actor,string login,string password,bool admin) {
   if(S.Users.Count>0) Admin(actor); login=login.Trim();
   if(login.Length<3 || password.Length<6) throw new ArgumentException("Логин: минимум 3 символа. Пароль: минимум 6 символов.");
   if(S.Users.Any(x=>string.Equals(x.Login,login,StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("Логин уже существует.");
   var u=new User {Id=S.NextId++,Login=login,Admin=admin}; Passwords.Set(u,password); S.Users.Add(u); Record(actor,u.Id,0,"Создан пользователь "+login); return u;
  }
  public Feeder AddFeeder(User actor,int owner,string name,string kind) { Admin(actor); if(!S.Users.Any(x=>x.Id==owner&&!x.Admin)) throw new ArgumentException("Выберите владельца."); if(string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Укажите название."); var f=new Feeder {Id=S.NextId++,OwnerId=owner,Name=name,Kind=kind}; S.Feeders.Add(f); Record(actor,owner,f.Id,"Добавлена кормушка "+name); return f; }
  public void ConfigureFeeder(User actor,Feeder f,string name,int catId,string tags,decimal capacity,decimal dose,decimal rate,decimal? bowlCapacity=null) {
   Own(actor,f);
   if(string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Укажите название.");
   if(capacity<=0 || capacity<f.Tank) throw new ArgumentException("Вместимость должна вмещать текущий остаток в баке.");
   if(!S.Cats.Any(c=>c.Id==catId&&c.OwnerId==actor.Id)) throw new ArgumentException("Выберите своего кота.");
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
   Record(actor,actor.Id,f.Id,"Изменены настройки кормушки");
  }
  public void Refill(User u,Feeder f,decimal grams) { Own(u,f); if(grams<=0 || f.Tank+grams>f.Capacity) throw new ArgumentException("Количество должно быть положительным и помещаться в бак."); f.Tank+=grams; Record(u,f.OwnerId,f.Id,"Пополнение бака: "+grams+" г"); }
  public void Fault(User u,Feeder f,string fault) { Own(u,f); f.Fault=fault; Record(u,f.OwnerId,f.Id,"Состояние неисправности: "+fault); }
  public void ValidatePortion(Feeder f,decimal p) { if(p<=0 || p>f.Capacity) throw new ArgumentException("Порция должна быть от 1 до вместимости бака."); if(f.Kind=="Дозатор" && p%f.Dose!=0) throw new ArgumentException("Порция дозатора должна быть кратна "+f.Dose+" г."); }
  public Meal Feed(User u,Feeder f,decimal grams) { Own(u,f); ValidatePortion(f,grams); if(f.CatId==0) throw new ArgumentException("Сначала привяжите профиль кота."); return CreateMeal(u,f,grams,"Вручную",null); }
  Meal CreateMeal(User u,Feeder f,decimal grams,string source,string key) {
   var m=new Meal {Id=S.NextId++,FeederId=f.Id,CatId=f.CatId,Time=S.Clock,Plan=grams,Source=source,Key=key}; S.Meals.Add(m); Deliver(u,f,m,grams); return m;
  }
  public void Retry(User u,Meal m) { var f=S.Feeders.Single(x=>x.Id==m.FeederId); Own(u,f); if(m.Plan<=m.Given) throw new ArgumentException("Порция уже выдана полностью."); if(f.CatId!=m.CatId) throw new ArgumentException("Кормушка уже назначена другому коту."); Deliver(u,f,m,m.Plan-m.Given); }
  public void Service(User user,Feeder f,bool charge,bool repair) {
   Own(user,f);
   if(charge) { f.Battery=100; Record(user,f.OwnerId,f.Id,"Аккумулятор заряжен до 100 %"); }
   if(repair) {
    f.Wear=0; f.Fault="Нет";
    Record(user,f.OwnerId,f.Id,"Механизм обслужен, неисправность устранена");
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
   f.Fault=roll<chance/2?"Потеря связи":"Ошибка датчика";
   Record(null,f.OwnerId,f.Id,"Случайная неисправность — "+f.Fault);
  }
  void Deliver(User u,Feeder f,Meal m,decimal wanted) {
   decimal given=0; string reason="Успешно";
   CheckFailure(f);
   if(f.Battery<=0)reason="Аккумулятор разряжен";
   else if(f.Wear>=100)reason="Требуется обслуживание";
   else if(f.Fault=="Потеря связи" || f.Fault=="Ошибка датчика") reason=f.Fault;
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
   S.Attempts.Add(new Attempt {Id=S.NextId++,MealId=m.Id,Time=S.Clock,Requested=wanted,Given=given,Result=reason});
   string detail="Кормление #"+m.Id+": выдано "+given+" из "+wanted+" г; "+reason;
   if(f.Kind!="Дозатор" && given>0) detail+="; расчётное время мотора "+(given/f.Rate).ToString("0.##")+" с";
   Record(u,f.OwnerId,f.Id,detail);
   if(m.Given<m.Plan) S.Notices.Add(new Notice {Id=S.NextId++,FeederId=f.Id,MealId=m.Id,Time=S.Clock,Text=reason+"; недодано "+(m.Plan-m.Given)+" г"});
   else foreach(var n in S.Notices.Where(x=>x.MealId==m.Id)) n.Resolved=true;
  }
  public void Advance(int seconds) {
   if(seconds<1 || seconds>86400) throw new ArgumentException("Шаг симуляции: 1–86400 секунд.");
   DateTime end=S.Clock.AddSeconds(seconds);
   var events=new List<Tuple<DateTime,Schedule,int,Slot>>();
   foreach(var sc in S.Schedules) for(var day=S.Clock.Date;day<=end.Date;day=day.AddDays(1)) {
    if(day<sc.Start.Date || day>sc.End.Date) continue;
    foreach(var slot in sc.Slots) { var t=day.AddMinutes(slot.Minute); if(t<=S.Clock || t>end) continue; foreach(var id in sc.Feeders) events.Add(Tuple.Create(t,sc,id,slot)); }
   }
   foreach(var ev in events.OrderBy(x=>x.Item1).ThenBy(x=>x.Item2.Id)) {
    EatUntil(ev.Item1); var f=S.Feeders.SingleOrDefault(x=>x.Id==ev.Item3); if(f==null) continue;
    string key=ev.Item2.Id+"/"+f.Id+"/"+ev.Item1.ToString("yyyyMMddHHmm");
    if(!S.Meals.Any(x=>x.Key==key)) CreateMeal(null,f,ev.Item4.Portion,"Расписание: "+ev.Item2.Name,key);
   }
   EatUntil(end);
  }
  void EatUntil(DateTime end) {
   while(S.Clock<end) { DateTime next=S.Clock.Date.AddDays(1); if(next>end) next=end;
    foreach(var cat in S.Cats) { decimal appetite=cat.Appetite(S.Clock,next); foreach(var f in S.Feeders.Where(x=>x.CatId==cat.Id).OrderBy(x=>x.Id)) { decimal eaten=Math.Min(f.Bowl,appetite); if(eaten>0) { f.Bowl-=eaten; appetite-=eaten; S.Eating.Add(new Eating {CatId=cat.Id,FeederId=f.Id,Time=next.AddTicks(-1),Grams=eaten});S.Logs.Add(new Log{Time=next.AddTicks(-1),OwnerId=f.OwnerId,FeederId=f.Id,Actor="Система",Text="Кот "+cat.Name+" съел "+eaten.ToString("0.###")+" г; в миске "+f.Bowl.ToString("0.###")+" г"}); } } }
    // 0.36 percentage points per simulated hour, independent of the timer step.
    foreach(var f in S.Feeders) {
     decimal previous=f.Battery;
     f.Battery=Math.Max(0,previous-(next-S.Clock).Ticks/100000000000m);
     if(previous>0 && f.Battery==0) S.Logs.Add(new Log{Time=next,OwnerId=f.OwnerId,FeederId=f.Id,Actor="Система",Text="Аккумулятор разряжен"});
    }
    S.Clock=next;
   }
  }
  public void SaveSchedule(User actor,Schedule sc,bool imported) {
   if(actor.Admin) { if(!imported) throw new ArgumentException("Администратор может импортировать шаблон, но не назначать кормления."); sc.OwnerId=actor.Id; sc.Feeders.Clear(); }
   else { sc.OwnerId=actor.Id; foreach(int id in sc.Feeders) Own(actor,S.Feeders.Single(x=>x.Id==id)); }
   if(string.IsNullOrWhiteSpace(sc.Name)||sc.End.Date<sc.Start.Date||sc.Slots.Count==0) throw new ArgumentException("Проверьте название, даты и пункты расписания.");
   if(sc.Slots.Any(x=>x==null||x.Minute<0||x.Minute>=1440||x.Portion<=0)||sc.Slots.GroupBy(x=>x.Minute).Any(g=>g.Count()>1)) throw new ArgumentException("Неверное время, порция или повторяющееся время.");
   foreach(int id in sc.Feeders) { var f=S.Feeders.Single(x=>x.Id==id); if(f.CatId==0) throw new ArgumentException("У каждой назначенной кормушки должен быть кот."); foreach(var slot in sc.Slots) ValidatePortion(f,slot.Portion); }
   if(sc.Id==0) { sc.Id=S.NextId++; S.Schedules.Add(sc); } else { var old=S.Schedules.Single(x=>x.Id==sc.Id); if(old.OwnerId!=actor.Id) throw new ArgumentException("Чужое расписание нельзя редактировать."); S.Schedules[S.Schedules.IndexOf(old)]=sc; }
   Record(actor,actor.Id,0,"Сохранено расписание: "+sc.Name);
  }
 }
}
