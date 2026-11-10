using System;
using System.IO;
using System.Linq;

namespace CatFeeder {
 public static class Tests {
  static int count;
  static void Check(bool condition,string name) {if(!condition)throw new Exception("FAIL: "+name);count++;}
  static void Denied(Action action,string name) {bool denied=false;try{action();}catch(ArgumentException){denied=true;}catch(InvalidOperationException){denied=true;}Check(denied,name);}
  public static void Run() {
   string result=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results.txt");
   try {
    var s=new State();var e=new Engine(s);var admin=e.Register(null,"admin","secret123",true);var u=e.Register(admin,"owner","secret123",false);var other=e.Register(admin,"other","secret123",false);
    Check(Passwords.Check(u,"secret123")&&!Passwords.Check(u,"wrong"),"Password hashing");
    var cat=new Cat{Id=s.NextId++,OwnerId=u.Id,Name="Барсик",DailyNorm=60};s.Cats.Add(cat);
    var f=e.AddFeeder(admin,u.Id,"Дозатор","Дозатор");f.CatId=cat.Id;
    Denied(delegate{e.Refill(admin,f,10);},"Admin cannot feed/refill");Denied(delegate{e.Feed(other,f,10);},"Owner isolation");
    Denied(delegate{e.Refill(u,f,1001);},"Tank capacity");e.Refill(u,f,100);
    Denied(delegate{e.Feed(u,f,15);},"Dose divisibility");var m=e.Feed(u,f,20);Check(f.Tank==80&&f.Bowl==20&&m.Given==20,"Manual feed conservation");
    e.Fault(u,f,"Заклинивание");f.JamAfter=10;var partial=e.Feed(u,f,30);Check(partial.Given==10,"Partial jam delivery");e.Fault(u,f,"Нет");e.Retry(u,partial);Check(partial.Plan==30&&partial.Given==30&&s.Attempts.Count(x=>x.MealId==partial.Id)==2,"Retry maintains plan");Check(s.Notices.Where(x=>x.MealId==partial.Id).All(x=>x.Resolved),"Notice resolved on successful retry");Denied(delegate{e.Retry(u,partial);},"No extra retry");
    e.Fault(u,f,"Потеря связи");decimal before=f.Tank;var failed=e.Feed(u,f,10);Check(failed.Given==0&&f.Tank==before,"Offline blocks feed");e.Fault(u,f,"Ошибка датчика");Check(e.Feed(u,f,10).Given==0,"Sensor blocks feed");e.Fault(u,f,"Нет");
    var sc=new Schedule{Name="День",Start=s.Clock.Date,End=s.Clock.Date.AddDays(1)};sc.Feeders.Add(f.Id);sc.Slots.Add(new Slot{Minute=8*60,Portion=10});sc.Slots.Add(new Slot{Minute=9*60,Portion=10});e.SaveSchedule(u,sc,false);e.Advance(3*3600);Check(s.Meals.Count(x=>x.Source.StartsWith("Расписание"))==2,"Accelerated clock crosses every event");e.Advance(60);Check(s.Meals.Count(x=>x.Source.StartsWith("Расписание"))==2,"No duplicate scheduled meals");
    Check(s.Eating.Sum(x=>x.Grams)>0&&f.Bowl>=0,"Eating bounded by available food");Check(s.Attempts.Sum(x=>x.Given)==s.Feeders.Sum(x=>x.Bowl)+s.Eating.Sum(x=>x.Grams),"Mass conservation");
    var screw=e.AddFeeder(admin,u.Id,"Винт","Весы и винт");screw.CatId=cat.Id;e.Refill(u,screw,7);Check(e.Feed(u,screw,13).Given==7&&screw.Tank==0,"Screw supports arbitrary partial portion");Check(e.Feed(u,screw,5).Given==0,"Empty tank");
    var bad=new Schedule{Name="Ошибка",Start=s.Clock.Date,End=s.Clock.Date};bad.Slots.Add(new Slot{Minute=1500,Portion=10});int n=s.Schedules.Count;Denied(delegate{e.SaveSchedule(u,bad,false);},"Invalid schedule rejected");Check(s.Schedules.Count==n,"Invalid import leaves schedules unchanged");
    var template=new Schedule{Name="Шаблон",Start=s.Clock.Date,End=s.Clock.Date};template.Feeders.Add(f.Id);template.Slots.Add(new Slot{Minute=600,Portion=10});e.SaveSchedule(admin,template,true);Check(template.Feeders.Count==0,"Admin imports unassigned template");
    string temp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"catfeeder-test-"+Guid.NewGuid()+".json");try{Storage.Save(s,temp);Storage.Save(s,temp);var loaded=Storage.Load(temp);Check(loaded.Meals.Count==s.Meals.Count&&loaded.Clock==s.Clock&&loaded.Attempts.Sum(x=>x.Given)==s.Attempts.Sum(x=>x.Given),"JSON persistence roundtrip");Check(File.Exists(temp+".bak"),"Backup created");}finally{if(File.Exists(temp))File.Delete(temp);if(File.Exists(temp+".bak"))File.Delete(temp+".bak");}
    using(var form=new MainForm(e,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"unused-test.json"),u)){form.ValidateView(u);Check(true,"Owner UI construction and binding");form.ValidateView(admin);Check(true,"Administrator UI construction and binding");}
    File.WriteAllText(result,"PASS: "+count+" checks\r\n"+DateTime.Now.ToString("s"));Environment.ExitCode=0;
   } catch(Exception ex) {File.WriteAllText(result,ex.ToString());Environment.ExitCode=1;}
  }
 }
}

