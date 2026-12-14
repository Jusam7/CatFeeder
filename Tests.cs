using System;
using System.IO;
using System.Linq;

namespace CatFeeder {
 public static class Tests {
  static int count;
  static void Check(bool condition,string name) {if(!condition)throw new Exception("FAIL: "+name);count++;}
  static void Denied(Action action,string name) {bool denied=false;try{action();}catch(ArgumentException){denied=true;}catch(InvalidOperationException){denied=true;}Check(denied,name);}
  static bool HasValue(System.Windows.Forms.DataGridView grid,string column,string value) {
   return grid.Rows.Cast<System.Windows.Forms.DataGridViewRow>().Any(r=>object.Equals(r.Cells[column].Value,value));
  }
  static void HardwareTests(User owner,User other) {
   var state=new State();
   var e=new Engine(state);
   var f=new Feeder{Id=1,OwnerId=owner.Id,CatId=2,Tank=160,Kind="Дозатор",BowlCapacity=25};
   state.Feeders.Add(f);
   var m=e.Feed(owner,f,30);
   Check(m.Given==20 && f.Bowl==20 && f.Tank==140,"Bowl space respects whole doses");
   Check(f.Battery==99 && f.Wear==0.2m,"Only delivered food consumes resources");
   Check(e.Feed(owner,f,10).Given==0 && f.Battery==99,"No motor consumption on blocked dose");
   f.Bowl=0; f.Battery=0.5m;
   var low=e.Feed(owner,f,20);
   Check(low.Given==10 && f.Battery==0,"Battery bounds partial delivery");
   Denied(delegate{e.Service(other,f,true,true);},"Service owner isolation");
   e.Service(owner,f,true,false); e.Retry(owner,low);
   Check(low.Given==20 && f.Battery==99.5m && f.Wear==0.4m,"Recharge and retry only missing grams");
   f.Bowl=0; f.Wear=99.9m;
   Check(e.Feed(owner,f,20).Given==10 && f.Wear==100,"Motor lifetime");
   Check(e.Feed(owner,f,10).Given==0,"Worn motor stopped");
   e.Service(owner,f,false,true);
   Check(f.Wear==0 && f.Battery==99,"Repair preserves battery");
   f.RandomFaults=true; e.FaultRoll=delegate{return 0.007;};
   Check(e.Feed(owner,f,10).Given==0 && f.Fault=="Потеря связи","Generated fault persists");
   e.Service(owner,f,true,true);Check(f.Offline,"Service cannot restore Wi-Fi");e.Fault(owner,f,"Нет"); f.RandomFaults=false;
   f.Dose=7;
   int attempts=state.Attempts.Count;
   Denied(delegate{e.Retry(owner,m);},"Retry rejects non-divisible remainder");
   Check(state.Attempts.Count==attempts && m.Given==20,"Rejected retry preserves meal");
   f.Dose=10;
   e.Advance(3600);
   Check(f.Battery==99.64m && f.Fault=="Нет","Idle drain after service");
   f.Battery=0.36m; f.Bowl=0;
   state.Schedules.Add(new Schedule{Start=state.Clock.Date,End=state.Clock.Date,Feeders={1},Slots={new Slot{Minute=540,Portion=10}}});
   e.Advance(3600);
   Check(f.Battery==0 && state.Meals.Last().Given==0 && state.Meals.Last().Time.Hour==9,"Discharge before scheduled feed");
   Check(OverviewPanel.FeederStatus(f)=="Нет заряда","Discharge visible on overview");
   f.Battery=100; f.Wear=100;
   Check(OverviewPanel.FeederStatus(f)=="Нужен ремонт","Service status");
   f.Wear=0; f.Bowl=20;
   Check(OverviewPanel.FeederStatus(f)=="Миска полна","No space for one dose");
   f.RandomFaults=true;
   var restored=Storage.Json().Deserialize<Feeder>(Storage.Json().Serialize(f));
   Check(restored.BowlCapacity==25 && restored.RandomFaults && restored.Battery==100,"Hardware settings saved");
   var legacy=Storage.Json().Deserialize<Feeder>("{}");
   Check(legacy.Battery==100 && legacy.BowlCapacity==200 && !legacy.RandomFaults,"Old feeder defaults");
  }
  static void ScenarioTests() {
   var s=new State();var e=new Engine(s);
   var a=e.Register(null,"admin","sample",true);
   var u=e.Register(null,"alice","sample",false);
   var b=e.Register(null,"boris","sample",false);
   e.Activate(u);e.SetSpeed(720);
   var day=s.Clock.Date;var cat=new Cat{Id=s.Allocate(s.Cats,x=>x.Id),OwnerId=u.Id,Name="Кот",DailyNorm=30};
   s.Cats.Add(cat);
   var f=e.AddFeeder(u,u.Id,"Дома","Дозатор");f.CatId=cat.Id;e.Refill(u,f,40);
   var g=e.AddFeeder(u,u.Id,"Вторая","Весы и винт");g.CatId=cat.Id;e.Refill(u,g,500);
   var other=e.AddFeeder(b,b.Id,"Другая","Дозатор");
   var plan=new Schedule{Name="Утро",Start=day,End=day.AddDays(10),Feeders={f.Id},Slots={new Slot{Minute=480,Portion=20}}};
   e.SaveSchedule(u,plan,false);
   var conflict=new Schedule{Name="Дубль",Start=day,End=day,Feeders={f.Id},Slots=plan.Slots};
   Denied(delegate{e.SaveSchedule(u,conflict,false);},"Conflict between separate plans");
   conflict.Paused=true;e.SaveSchedule(u,conflict,false);
   Check(e.Forecast(f).StartsWith("2 "),"Forecast excludes paused plans");
   var excess=new Schedule{Name="Лимит",Start=day,End=day,Feeders={g.Id},Slots=plan.Slots};
   e.ConfirmLimit=text=>false;
   Denied(delegate{e.SaveSchedule(u,excess,false);},"Combined daily norm across devices");
   Denied(delegate{e.Feed(u,g,20);},"Manual plus scheduled daily norm");
   e.ConfirmLimit=null;
   e.Fault(u,f,"Потеря связи");
   Denied(delegate{e.ConfigureFeeder(u,f,"Новая",cat.Id,"",1000,10,5);},"Offline settings locked");
   e.Advance(3600);
   Check(s.Meals.Count==1 && s.Meals[0].Given==20 && s.Meals[0].Pending,"Autonomous delivery buffered");
   Check(e.Issued(cat.Id,day,true)==0 && other.Battery==100,"No unsynced totals or cross-owner battery drain");
   e.Activate(b);Check(s.Clock.Hour==7 && s.Speed==60,"Independent clock and speed");
   e.Advance(7200);e.Activate(u);
   Check(s.Clock.Hour==8 && s.Speed==720 && f.Tank==20,"Owner context restored");
   string temp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"catfeeder-test-"+Guid.NewGuid()+".json");
   try {
    Storage.Save(s,temp);var copy=Storage.Load(temp);var engine=new Engine(copy);
    engine.Activate(copy.Users.Single(x=>x.Id==b.Id));
    Check(copy.Clock.Hour==9 && copy.Meals.Single().Pending,"Clocks and pending data persist");
   } finally {if(File.Exists(temp))File.Delete(temp);}
   e.Fault(u,f,"Нет");
   Check(e.Issued(cat.Id,day,true)==20 && !s.Meals[0].Pending,"Reconnect synchronizes once");
   var supply=s.Notices.First(x=>x.Category=="tank");
   e.ReadNotice(u,supply,false);Check(supply.Seen && !supply.Resolved,"Read is not resolved");
   e.Refill(u,f,400);Check(supply.Resolved,"Refill clears low supply");
   e.Share(u,g,b.Login,true);e.Activate(b);
   var shared=e.Feed(b,g,10);
   Check(shared.Given==10&&shared.Time.Hour==8,"Shared feed on device owner clock");
   Denied(delegate{e.Refill(b,g,20);},"Guest cannot change model");
   Denied(delegate{e.Share(b,g,u.Login,true);},"No guest delegation");
   e.Activate(u);e.Share(u,g,b.Login,false);
   Denied(delegate{e.Feed(b,g,10);},"Revocation immediate");
   e.Fault(u,g,"Ошибка датчика");var missed=e.Feed(u,g,20);e.Fault(u,g,"Нет");
   var n=s.Notices.Single(x=>x.MealId==missed.Id);e.ReadNotice(u,n,true);
   Check(n.Closed&&!n.Resolved,"Close without resolving");
   var later=new Schedule{Name="Позже",Start=day,End=day,Feeders={f.Id},Slots={new Slot{Minute=540,Portion=10}}};
   e.SaveSchedule(u,later,false);e.Advance(3600);
   Denied(delegate{e.Retry(u,missed);},"Next scheduled meal expires retry");
   e.Fault(u,g,"Ошибка датчика");var late=e.Feed(u,g,10);e.Fault(u,g,"Нет");
   e.Advance(15*3600+60);Denied(delegate{e.Retry(u,late);},"Previous day expires retry");
   var once=new Schedule{Days=1,Start=day,End=day.AddDays(7)};
   Check(Enumerable.Range(0,7).Count(i=>once.Runs(day.AddDays(i)))==1,"Day mask");
   Denied(delegate{e.ArchiveCat(u,cat);},"Assigned cat cannot be archived");
   e.Detach(u,f,true);Check(f.Archived&&!plan.Feeders.Contains(f.Id)&&s.Meals.Any(m=>m.FeederId==f.Id),"Archive keeps history");
   Denied(delegate{e.Feed(u,f,10);},"Archived feeder locked");
   var spare=e.AddFeeder(u,u.Id,"Запасная","Дозатор");e.Refill(u,spare,100);
   Denied(delegate{e.Transfer(u,spare,b);},"Transfer requires administrator");
   var moved=e.Transfer(a,spare,b);Check(moved.Id!=spare.Id&&moved.OwnerId==b.Id&&spare.Archived&&moved.Tank==100,"Transfer preserves stock and isolates history");
   e.Detach(u,g,true);e.ArchiveCat(u,cat);Check(cat.Archived,"Cat archived after detachment");
  }
  public static void Run() {
   string result=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results.txt");
   try {
    var s=new State();var e=new Engine(s);var admin=e.Register(null,"admin","secret123",true);var u=e.Register(null,"owner","secret123",false);var other=e.Register(admin,"other","secret123",false);
    Check(admin.Id==1 && u.Id==2 && other.Id==3,"User sequence");
    var legacyIds=Storage.Json().Deserialize<State>("{\"NextId\":80,\"Feeders\":[{\"Id\":4},{\"Id\":5}]}");
    Check(legacyIds.Allocate(legacyIds.Feeders,x=>x.Id)==6 && legacyIds.Allocate(legacyIds.Cats,x=>x.Id)==1,"Legacy IDs preserved and sequences separated");
    Check(MainForm.Numbered(new[]{"Кухня","Кухня"}).SequenceEqual(new[]{"1: Кухня","2: Кухня"}),"Duplicate names numbered locally");
    Check(MainForm.EventText("Кормление #42: выдано 10 г")=="Кормление: выдано 10 г","Legacy log IDs hidden");
    ScenarioTests();e.Activate(u);HardwareTests(u,other);
    Check(!u.Admin && s.Users.Contains(u),"Self registration");
    Denied(delegate{e.Register(null," OWNER ","secret123",false);},"Duplicate login");
    Denied(delegate{e.Register(null,"root","secret123",true);},"No public admin registration");
    Denied(delegate{e.AddFeeder(u,other.Id,"X","Дозатор");},"Cannot add for another owner");
    Denied(delegate{e.AddFeeder(null,u.Id,"X","Дозатор");},"Anonymous feeder");
    Denied(delegate{e.AddFeeder(u,u.Id,"X","Unknown");},"Unknown type");
    var daytime=new Cat{DailyNorm=60,Rhythm="Дневной"};
    var night=new Cat{DailyNorm=60,Rhythm="Ночной"};
    var dawn=s.Clock.Date.AddHours(8); var dusk=dawn.AddHours(12);
    Check(daytime.Appetite(dawn,dusk)==45 && night.Appetite(dawn,dusk)==15,"Opposite daily rhythms");
    Check(daytime.Appetite(dawn.AddHours(-1),dawn.AddHours(1))==5,"Step spanning rhythm change");
    var daily=new State();daily.Cats.Add(daytime);
    daily.Feeders.Add(new Feeder{Id=1,Bowl=20});daily.Feeders.Add(new Feeder{Id=2,Bowl=60});
    new Engine(daily).Advance(86400);
    Check(daily.Eating.Sum(x=>x.Grams)==60 && daily.Feeders.Last().Bowl==20,"Single daily norm across bowls and midnight");
    Check(Passwords.Check(u,"secret123")&&!Passwords.Check(u,"wrong"),"Password hashing");
    var cat=new Cat{Id=s.Allocate(s.Cats,x=>x.Id),OwnerId=u.Id,Name="Барсик",DailyNorm=60};s.Cats.Add(cat);
    var f=e.AddFeeder(u,u.Id,"Дозатор","Дозатор");f.CatId=cat.Id;
    Denied(delegate{e.Refill(admin,f,10);},"Admin cannot feed/refill");Denied(delegate{e.Feed(other,f,10);},"Owner isolation");
    Denied(delegate{e.Refill(u,f,1001);},"Tank capacity");e.Refill(u,f,100);
    Denied(delegate{e.Feed(u,f,15);},"Dose divisibility");var m=e.Feed(u,f,20);Check(f.Tank==80&&f.Bowl==20&&m.Given==20,"Manual feed conservation");
    e.Fault(u,f,"Заклинивание");f.JamAfter=10;var partial=e.Feed(u,f,30);Check(partial.Given==10,"Partial jam delivery");e.Fault(u,f,"Нет");e.Retry(u,partial);Check(partial.Plan==30&&partial.Given==30&&s.Attempts.Count(x=>x.MealId==partial.Id)==2,"Retry maintains plan");Check(s.Notices.Where(x=>x.MealId==partial.Id).All(x=>x.Resolved),"Notice resolved on successful retry");Denied(delegate{e.Retry(u,partial);},"No extra retry");
    e.Fault(u,f,"Потеря связи");decimal before=f.Tank;var failed=e.Feed(u,f,10);Check(failed.Given==0&&f.Tank==before,"Offline blocks feed");Denied(delegate{e.Fault(u,f,"Ошибка датчика");},"No scale on dispenser");e.Fault(u,f,"Нет");
    var sc=new Schedule{Name="День",Start=s.Clock.Date,End=s.Clock.Date.AddDays(1)};sc.Feeders.Add(f.Id);sc.Slots.Add(new Slot{Minute=8*60,Portion=10});sc.Slots.Add(new Slot{Minute=9*60,Portion=10});e.SaveSchedule(u,sc,false);e.Advance(3*3600);Check(s.Meals.Count(x=>x.Source.StartsWith("Расписание"))==2,"Accelerated clock crosses every event");e.Advance(60);Check(s.Meals.Count(x=>x.Source.StartsWith("Расписание"))==2,"No duplicate scheduled meals");
    Check(s.Eating.Sum(x=>x.Grams)>0&&f.Bowl>=0,"Eating bounded by available food");Check(s.Attempts.Sum(x=>x.Given)==s.Feeders.Sum(x=>x.Bowl)+s.Eating.Sum(x=>x.Grams),"Mass conservation");
    var screw=e.AddFeeder(admin,u.Id,"Винт","Весы и винт");screw.CatId=cat.Id;e.Refill(u,screw,7);e.Fault(u,screw,"Ошибка датчика");Check(e.Feed(u,screw,10).Given==0,"Sensor blocks screw");e.Fault(u,screw,"Нет");Check(e.Feed(u,screw,13).Given==7&&screw.Tank==0,"Screw supports arbitrary partial portion");Check(e.Feed(u,screw,5).Given==0,"Empty tank");
    var large=new Schedule{Name="Большая порция",Start=s.Clock.Date,End=s.Clock.Date,
     Feeders={screw.Id},Slots={new Slot{Minute=600,Portion=20}}};
    e.ConfigureFeeder(u,screw,"Винт",cat.Id,"",30,10,5);
    e.SaveSchedule(u,large,false);
    Denied(delegate{e.ConfigureFeeder(u,screw,"Новое имя",cat.Id,"",10,10,5);},"Feeder settings preserve assigned schedule capacity");
    Check(screw.Capacity==30&&screw.Name=="Винт","Rejected feeder settings leave existing values intact");
    Denied(delegate{e.ConfigureFeeder(u,f,f.Name,cat.Id,"",f.Capacity,6,f.Rate);},"Feeder settings preserve assigned schedule dosage");
    var bad=new Schedule{Name="Ошибка",Start=s.Clock.Date,End=s.Clock.Date};bad.Slots.Add(new Slot{Minute=1500,Portion=10});int n=s.Schedules.Count;Denied(delegate{e.SaveSchedule(u,bad,false);},"Invalid schedule rejected");Check(s.Schedules.Count==n,"Invalid import leaves schedules unchanged");
    bad.Slots[0]=null;
    Denied(delegate{e.SaveSchedule(u,bad,true);},"Null schedule slot rejected");
    var template=new Schedule{Name="Шаблон",Start=s.Clock.Date,End=s.Clock.Date};template.Feeders.Add(f.Id);template.Slots.Add(new Slot{Minute=600,Portion=10});e.SaveSchedule(admin,template,true);Check(template.Feeders.Count==0,"Admin imports unassigned template");
    string temp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"catfeeder-test-"+Guid.NewGuid()+".json");try{Storage.Save(s,temp);Storage.Save(s,temp);var loaded=Storage.Load(temp);Check(loaded.Meals.Count==s.Meals.Count&&loaded.Clock==s.Clock&&loaded.Attempts.Sum(x=>x.Given)==s.Attempts.Sum(x=>x.Given),"JSON persistence roundtrip");Check(File.Exists(temp+".bak"),"Backup created");}finally{if(File.Exists(temp))File.Delete(temp);if(File.Exists(temp+".bak"))File.Delete(temp+".bak");}
    var alienFeeder=e.AddFeeder(admin,other.Id,"Чужая кормушка","Дозатор");
    s.Cats.Add(new Cat{Id=s.Allocate(s.Cats,x=>x.Id),OwnerId=other.Id,Name="Чужой кот",DailyNorm=50});
    using(var form=new MainForm(e,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"unused-test.json"),u)){
     form.ValidateView(u);Check(true,"Owner UI layout");
     var analytics=form.SetAnalyticsPeriodForTests(s.Clock.Date,s.Clock.Date);
     Check(analytics.Rows.Count==1,"Analytics displays valid period");
     form.SetAnalyticsPeriodForTests(s.Clock.Date,s.Clock.Date.AddDays(-1));
     Check(analytics.Rows.Count==0&&analytics.Tag!=null,"Invalid period clears previous analytics and shows reason");
     form.SetAnalyticsPeriodForTests(s.Clock.Date,s.Clock.Date);
     Check(analytics.Rows.Count==1&&analytics.Tag==null,"Valid period restores analytics");
     var feederGrid=form.ViewGrid("Кормушки");
     Check(f.Id==1 && cat.Id==1 && sc.Id==1 && m.Id==1,"Independent object sequences");
     Check(feederGrid.Columns["RowNumber"].DisplayIndex==0 && feederGrid.Rows[0].Cells["RowNumber"].FormattedValue.ToString()=="1","First row numbered");
     feederGrid.Sort(feederGrid.Columns["Название"],System.ComponentModel.ListSortDirection.Descending);
     Check(feederGrid.Rows[1].Cells["RowNumber"].FormattedValue.ToString()=="2","Sorted row numbers");
     form.SearchForTests("Кормушки",screw.Name);
     Check(feederGrid.Rows.Count==1 && feederGrid.Rows[0].Cells["RowNumber"].FormattedValue.ToString()=="1" && (int)feederGrid.Rows[0].Cells["Id"].Value==screw.Id,"Filtered display retains original ID");
     form.SearchForTests("Кормушки","");var catGrid=form.ViewGrid("Коты");
     Check(feederGrid.Columns.Contains("Заряд") && feederGrid.Columns.Contains("Износ") && catGrid.Columns.Contains("Ритм"),"Simulation columns");
     Check(feederGrid.Rows.Count==2&&HasValue(feederGrid,"Название",f.Name)&&HasValue(feederGrid,"Название",screw.Name)&&
      !HasValue(feederGrid,"Название",alienFeeder.Name)&&!feederGrid.Columns["Id"].Visible,"Feeder labels and owner filter");
     Check(catGrid.Rows.Count==1&&HasValue(catGrid,"Имя","Барсик"),"Cat profile shown to owner");
     Check(form.ViewGrid("Пользователи")==null,"User grid not created for owner");
     var selected=feederGrid.Rows.Cast<System.Windows.Forms.DataGridViewRow>().Single(r=>(int)r.Cells["Id"].Value==screw.Id);
     feederGrid.CurrentCell=selected.Cells["Название"];
     form.SelectPage("Кормушки");feederGrid.CurrentCell=selected.Cells["Название"];
     form.SelectPage("Симуляция");
     Check((int)form.ViewGrid("Симуляция").CurrentRow.Cells["Id"].Value==screw.Id,"Simulation follows selected feeder");
     form.SelectPage("Кормушки");
     f.Name="Кухня";s.Cats.Add(new Cat{Id=s.Allocate(s.Cats,x=>x.Id),OwnerId=u.Id,Name="Мурка",DailyNorm=55});form.RefreshViewForTests();
     Check(HasValue(feederGrid,"Название","Кухня")&&(int)feederGrid.CurrentRow.Cells["Id"].Value==screw.Id,"Refresh keeps selection and updated label");
     Check(catGrid.Rows.Count==2&&HasValue(catGrid,"Имя","Мурка"),"Added cat visible after refresh");
     form.ValidateView(admin);Check(form.ViewGrid("Симуляция")==null,"Admin layout without simulation controls");
     var userGrid=form.ViewGrid("Пользователи");
     Check(userGrid.Rows.Count==3&&HasValue(userGrid,"Логин","owner")&&HasValue(userGrid,"Логин","admin")&&
      !userGrid.Columns.Contains("Salt")&&!userGrid.Columns.Contains("Hash"),"Admin grid displays users, not secrets");
     e.Register(admin,"new-owner","test-password",false);form.RefreshViewForTests();
     Check(userGrid.Rows.Count==4&&HasValue(userGrid,"Логин","new-owner"),"New owner visible after refresh");
     Check(form.ViewGrid("Кормушки").Rows.Count==3&&form.ViewGrid("Коты").Rows.Count==3,"Admin sees all entities");
     form.ValidateView(u);Check(form.ViewGrid("Пользователи")==null,"Returning to owner removes admin grid");
     var emptyOwner=e.Register(admin,"empty-owner","test-password",false);
     form.Size=form.MinimumSize;form.ValidateView(emptyOwner);
     var emptyGrid=form.ViewGrid("Коты");
     Check(emptyGrid.Rows.Count==0&&emptyGrid.Columns.Contains("Имя"),"Empty grid retains headers at minimum window size");
     s.Cats.Add(new Cat{Id=s.Allocate(s.Cats,x=>x.Id),OwnerId=emptyOwner.Id,Name="Первый кот",DailyNorm=45});form.RefreshViewForTests();
     Check(emptyGrid.Rows.Count==1&&HasValue(emptyGrid,"Имя","Первый кот"),"First cat appears without reopening the tab");
    }
    var demoState=new State();var demoEngine=new Engine(demoState);
    var demoAdmin=demoEngine.Register(null,"demo-admin","demo-pass",true);
    var demoOwner=demoEngine.Register(demoAdmin,"demo-owner","demo-pass",false);
    var demoCat=new Cat{Id=demoState.Allocate(demoState.Cats,x=>x.Id),OwnerId=demoOwner.Id,Name="Барсик",DailyNorm=60};demoState.Cats.Add(demoCat);
    var demoFeeder=demoEngine.AddFeeder(demoAdmin,demoOwner.Id,"Кухня","Дозатор");demoFeeder.CatId=demoCat.Id;
    demoEngine.Refill(demoOwner,demoFeeder,120);
    Check(OverviewPanel.FeederStatus(demoFeeder)=="Мало корма","Overview warns of low food");
    var planned=new Schedule{Name="Режим",Start=demoState.Clock.Date,End=demoState.Clock.Date.AddDays(1)};
    planned.Feeders.Add(demoFeeder.Id);planned.Slots.Add(new Slot{Minute=7*60,Portion=20});
    planned.Slots.Add(new Slot{Minute=8*60,Portion=30});demoEngine.SaveSchedule(demoOwner,planned,false);
    var next=OverviewPanel.NextFeeding(demoState,demoOwner,new[]{demoFeeder});
    Check(next!=null&&next.Time.Hour==8&&next.Grams==30,"Overview skips slots at or before current time");
    demoEngine.Advance(3600);
    next=OverviewPanel.NextFeeding(demoState,demoOwner,new[]{demoFeeder});
    Check(next!=null&&next.Time.Date==demoState.Clock.Date.AddDays(1)&&next.Time.Hour==7&&demoState.Meals.Count==1,"Overview rolls to next day after a scheduled feeding");
    using(var demoForm=new MainForm(demoEngine,null,demoOwner,true)){
     demoForm.ValidateView(demoOwner);
     demoForm.SearchForTests("Кормушки","КУХ");Check(demoForm.ViewGrid("Кормушки").Rows.Count==1,"Search accepts a case-insensitive partial match");
     demoForm.SearchForTests("Кормушки","Гостиная");Check(demoForm.ViewGrid("Кормушки").Rows.Count==0,"Search hides non-matching feeders");
     demoForm.SearchForTests("Кормушки","");Check(demoForm.ViewGrid("Кормушки").Rows.Count==1,"Clearing search restores feeders");
     demoForm.SwitchDemoRole();Check(demoForm.ViewGrid("Пользователи")!=null,"Demo switches to administrator");
     demoForm.SearchForTests("Пользователи","owner");Check(demoForm.ViewGrid("Пользователи").Rows.Count==1,"Admin can filter login list");
     demoForm.SwitchDemoRole();Check(demoForm.ViewGrid("Пользователи")==null,"Demo switches back to owner");
    }
    File.WriteAllText(result,"PASS: "+count+" checks\r\n"+DateTime.Now.ToString("s"));Environment.ExitCode=0;
   } catch(Exception ex) {File.WriteAllText(result,ex.ToString());Environment.ExitCode=1;}
  }
 }
}

