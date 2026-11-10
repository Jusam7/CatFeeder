using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;

namespace CatFeeder {
 static class Program {
  [STAThread] static void Main(string[] args) {
   if(args.Contains("--test")) { Tests.Run(); return; }
   Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
   if(args.Contains("--demo")) {
    var demo=new State();var de=new Engine(demo);var da=de.Register(null,"demo-admin","demo-admin",true);var du=de.Register(da,"demo-owner","demo-owner",false);
    var cat=new Cat {Id=demo.NextId++,OwnerId=du.Id,Name="Барсик",DailyNorm=60};demo.Cats.Add(cat);
    var f=de.AddFeeder(da,du.Id,"Кухня","Дозатор");f.CatId=cat.Id;de.Refill(du,f,500);
    var f2=de.AddFeeder(da,du.Id,"Гостиная","Весы и винт");f2.CatId=cat.Id;de.Refill(du,f2,300);de.Feed(du,f,20);
    var sc=new Schedule{Name="Утро и вечер",Start=demo.Clock.Date,End=demo.Clock.Date.AddDays(1)};sc.Feeders.Add(f.Id);sc.Slots.Add(new Slot{Minute=480,Portion=20});sc.Slots.Add(new Slot{Minute=1080,Portion=30});de.SaveSchedule(du,sc,false);
    Application.Run(new MainForm(de,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data","demo-state.json"),du));return;
   }
   string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"data","state.json"); State state;
   try { state=File.Exists(path)?Storage.Load(path):new State(); }
   catch(Exception ex) { MessageBox.Show("Не удалось прочитать данные. Они не будут перезаписаны. Резервная копия: state.json.bak\n"+ex.Message,"Ошибка данных"); return; }
   var engine=new Engine(state);
   if(state.Users.Count==0) {
    using(var d=new Editor("Первый запуск — создайте администратора")) {
     var login=d.TextField("Логин","admin"); var pass=d.TextField("Пароль (минимум 6 символов)",""); pass.UseSystemPasswordChar=true;
     d.ValidateAction=delegate { engine.Register(null,login.Text,pass.Text,true); Storage.Save(state,path); };
     if(d.ShowDialog()!=DialogResult.OK) return;
    }
   }
   Application.Run(new MainForm(engine,path));
  }
 }
 public class Editor:Form {
  FlowLayoutPanel body=new FlowLayoutPanel(); public Action ValidateAction;
  public Editor(string title) {
   Text=title; Width=590; Height=640; StartPosition=FormStartPosition.CenterParent; Font=new Font("Segoe UI",10); MinimizeBox=false; MaximizeBox=false;
   body.Dock=DockStyle.Fill; body.FlowDirection=FlowDirection.TopDown; body.WrapContents=false; body.AutoScroll=true; body.Padding=new Padding(14); Controls.Add(body);
   var footer=new FlowLayoutPanel {Dock=DockStyle.Bottom,Height=55,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(8)};
   var ok=new Button {Text="Сохранить",Width=120}; var cancel=new Button {Text="Отмена",Width=100,DialogResult=DialogResult.Cancel};
   ok.Click+=delegate {try {if(ValidateAction!=null) ValidateAction(); DialogResult=DialogResult.OK; Close();} catch(Exception ex) {MessageBox.Show(this,ex.Message,"Проверьте данные");}};
   footer.Controls.Add(ok); footer.Controls.Add(cancel); Controls.Add(footer); AcceptButton=ok; CancelButton=cancel;
  }
  void Label(string text) {body.Controls.Add(new Label {Text=text,AutoSize=true,MaximumSize=new Size(510,0),Margin=new Padding(0,8,0,3)});}
  public TextBox TextField(string label,string value) { Label(label); var c=new TextBox {Text=value,Width=510}; body.Controls.Add(c); return c; }
  public TextBox Multi(string label,string value) {var c=TextField(label,value); c.Multiline=true;c.Height=100;c.ScrollBars=ScrollBars.Vertical;return c;}
  public NumericUpDown Number(string label,decimal value,decimal min,decimal max) {Label(label);var c=new NumericUpDown {Minimum=min,Maximum=max,Value=Math.Max(min,Math.Min(max,value)),Width=200,DecimalPlaces=0};body.Controls.Add(c);return c;}
  public ComboBox Choice(string label,IEnumerable<string> items,string selected) {Label(label);var c=new ComboBox {Width=510,DropDownStyle=ComboBoxStyle.DropDownList};c.Items.AddRange(items.Cast<object>().ToArray());if(c.Items.Count>0)c.SelectedIndex=0;if(selected!=null)c.SelectedItem=selected;body.Controls.Add(c);return c;}
  public DateTimePicker Date(string label,DateTime value) {Label(label);var c=new DateTimePicker {Value=value,Format=DateTimePickerFormat.Short,Width=200};body.Controls.Add(c);return c;}
  public CheckedListBox Checks(string label,IEnumerable<string> items,IEnumerable<string> selected) {Label(label);var c=new CheckedListBox {Width=510,Height=105,CheckOnClick=true};foreach(var v in items)c.Items.Add(v,selected.Contains(v));body.Controls.Add(c);return c;}
 }
 public class MainForm:Form {
  Engine E; State S {get{return E.S;}} string path; User current; Timer timer=new Timer(); bool running;
  Label identity=new Label(); Label clock=new Label(); Label status=new Label(); TabControl tabs=new TabControl();
  DataGridView feeders,cats,schedules,meals,notices,logs,users,stats; Chart chart; DateTimePicker from,to; ComboBox speed;
  public MainForm(Engine engine,string file,User initial=null) {
   E=engine;path=file;Text="Кормушки • управление и симуляция";Width=1280;Height=830;MinimumSize=new Size(1050,680);StartPosition=FormStartPosition.CenterScreen;Font=new Font("Segoe UI",10);
   timer.Interval=1000;timer.Tick+=delegate {if(!running)return;try{E.Advance(S.Speed);Save();RefreshAll();}catch(Exception ex){running=false;MessageBox.Show(ex.Message,"Симуляция остановлена");}};
   Shown+=delegate {if(initial==null)Login();else{current=initial;Build();RefreshAll();timer.Start();}}; FormClosing+=delegate(object sender,FormClosingEventArgs ev){timer.Stop();try{Save();}catch(Exception ex){ev.Cancel=true;timer.Start();MessageBox.Show("Не удалось сохранить данные: "+ex.Message);}};
  }
  void Save() {Storage.Save(S,path);}
  internal void ValidateView(User user) {current=user;Build();RefreshAll();CreateControl();PerformLayout();foreach(TabPage page in tabs.TabPages){tabs.SelectedTab=page;page.CreateControl();page.PerformLayout();}if(tabs.TabPages.Count<7)throw new Exception("Missing application tabs");timer.Stop();}
  void Execute(Action a) {timer.Stop();try{a();Save();RefreshAll();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Действие не выполнено",MessageBoxButtons.OK,MessageBoxIcon.Warning);}finally{if(!IsDisposed)timer.Start();}}
  void Login() {
   running=false;timer.Stop();
   using(var d=new Editor("Вход в систему")) {
    var login=d.TextField("Логин","");var password=d.TextField("Пароль","");password.UseSystemPasswordChar=true;
    d.ValidateAction=delegate {var u=S.Users.FirstOrDefault(x=>string.Equals(x.Login,login.Text.Trim(),StringComparison.OrdinalIgnoreCase));if(u==null||!Passwords.Check(u,password.Text))throw new ArgumentException("Неверный логин или пароль.");current=u;};
    if(d.ShowDialog(this)!=DialogResult.OK){Close();return;}
   }
   Build();RefreshAll();timer.Start();
  }
  Button Button(FlowLayoutPanel panel,string text,Action action) {var b=new Button {Text=text,AutoSize=true,Height=34,Margin=new Padding(4)};b.Click+=delegate {Execute(action);};panel.Controls.Add(b);return b;}
  DataGridView Grid(TabPage p) {var g=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None};p.Controls.Add(g);return g;}
  TabPage Page(string title,out FlowLayoutPanel bar) {var p=new TabPage(title);tabs.TabPages.Add(p);bar=new FlowLayoutPanel {Dock=DockStyle.Top,Height=48,AutoScroll=true};p.Controls.Add(bar);return p;}
  void Bind(DataGridView grid,object data) {int? id=null;if(grid.CurrentRow!=null&&grid.Columns.Contains("Id"))id=Convert.ToInt32(grid.CurrentRow.Cells["Id"].Value);grid.DataSource=data;if(grid.Columns.Contains("Id"))grid.Columns["Id"].Visible=false;if(id.HasValue)foreach(DataGridViewRow r in grid.Rows)if(Convert.ToInt32(r.Cells["Id"].Value)==id.Value){r.Selected=true;grid.CurrentCell=r.Cells.Cast<DataGridViewCell>().First(x=>x.Visible);break;}}
  int Selected(DataGridView g) {if(g.CurrentRow==null)throw new ArgumentException("Выберите строку таблицы.");return Convert.ToInt32(g.CurrentRow.Cells["Id"].Value);}
  Feeder SelectedFeeder() {return S.Feeders.Single(x=>x.Id==Selected(feeders));}
  IEnumerable<Feeder> VisibleFeeders() {return S.Feeders.Where(x=>current.Admin||x.OwnerId==current.Id);}
  string FeederName(int id) {var f=S.Feeders.FirstOrDefault(x=>x.Id==id);return f==null?"—":f.Name;}
  string CatName(int id) {var c=S.Cats.FirstOrDefault(x=>x.Id==id);return c==null?"Не назначен":c.Name;}
  string OwnerName(int id) {var u=S.Users.FirstOrDefault(x=>x.Id==id);return u==null?"Система":u.Login;}
  void Build() {
   Controls.Clear();tabs=new TabControl {Dock=DockStyle.Fill};Controls.Add(tabs);
   var head=new FlowLayoutPanel {Dock=DockStyle.Top,Height=95,Padding=new Padding(10),BackColor=Color.FromArgb(234,241,248)};
   identity=new Label {Text=current.Login+" • "+(current.Admin?"Администратор":"Владелец"),Width=230,Height=30,TextAlign=ContentAlignment.MiddleLeft};head.Controls.Add(identity);
   clock=new Label {Width=230,Height=30,TextAlign=ContentAlignment.MiddleLeft};head.Controls.Add(clock);
   Button(head,"Сменить пользователя",delegate {Login();});
   if(!current.Admin) {
    Button(head,"Пуск / пауза",delegate{running=!running;E.Record(current,current.Id,0,running?"Симуляция запущена":"Симуляция приостановлена");});
    Button(head,"+1 час",delegate{E.Advance(3600);});
    speed=new ComboBox {Width=100,DropDownStyle=ComboBoxStyle.DropDownList};speed.Items.AddRange(new object[]{1,60,720,3600});speed.SelectedItem=S.Speed;head.Controls.Add(speed);
    speed.SelectedIndexChanged+=delegate{if(speed.SelectedItem!=null)Execute(delegate{S.Speed=Convert.ToInt32(speed.SelectedItem);E.Record(current,current.Id,0,"Скорость симуляции: ×"+S.Speed);});};
    head.Controls.Add(new Label {Text="× модельных секунд за секунду",AutoSize=true,Padding=new Padding(0,8,0,0)});
   }
   Controls.Add(head);status=new Label {Dock=DockStyle.Bottom,Height=34,Padding=new Padding(10,5,0,0),BackColor=Color.FromArgb(234,241,248)};Controls.Add(status);
   FlowLayoutPanel bar;var p=Page("Кормушки",out bar);feeders=Grid(p);bar.BringToFront();
   if(current.Admin) Button(bar,"Добавить кормушку",AddFeeder);
   else {Button(bar,"Настроить",EditFeeder);Button(bar,"Пополнить бак",Refill);Button(bar,"Покормить",Feed);Button(bar,"Неисправность",SetFault);}
   p=Page("Коты",out bar);cats=Grid(p);bar.BringToFront();if(!current.Admin){Button(bar,"Добавить кота",delegate{EditCat(false);});Button(bar,"Редактировать",delegate{EditCat(true);});}
   p=Page("Расписания",out bar);schedules=Grid(p);bar.BringToFront();
   if(!current.Admin){Button(bar,"Создать",delegate{EditSchedule(false);});Button(bar,"Редактировать / назначить",delegate{EditSchedule(true);});Button(bar,"Удалить",DeleteSchedule);}
   Button(bar,"Импорт JSON",ImportSchedule);Button(bar,"Экспорт JSON",ExportSchedule);
   p=Page("Кормления",out bar);meals=Grid(p);bar.BringToFront();Button(bar,"Показать попытки",ShowAttempts);if(!current.Admin)Button(bar,"Выдать остаток",delegate{E.Retry(current,S.Meals.Single(x=>x.Id==Selected(meals)));});
   p=Page("Уведомления",out bar);notices=Grid(p);bar.BringToFront();if(!current.Admin)Button(bar,"Отметить просмотренным",delegate{var n=S.Notices.Single(x=>x.Id==Selected(notices));E.Own(current,S.Feeders.Single(x=>x.Id==n.FeederId));n.Resolved=true;E.Record(current,current.Id,n.FeederId,"Просмотрено уведомление #"+n.Id);});
   p=Page("Журнал",out bar);logs=Grid(p);bar.BringToFront();Button(bar,"Экспорт CSV",ExportLogs);
   p=Page("Аналитика",out bar);
   from=new DateTimePicker {Format=DateTimePickerFormat.Short,Width=125,Value=S.Clock.Date.AddDays(-6)};to=new DateTimePicker {Format=DateTimePickerFormat.Short,Width=125,Value=S.Clock.Date};bar.Controls.Add(new Label{Text="С",AutoSize=true,Padding=new Padding(4,8,0,0)});bar.Controls.Add(from);bar.Controls.Add(new Label{Text="по",AutoSize=true,Padding=new Padding(4,8,0,0)});bar.Controls.Add(to);Button(bar,"Показать",RefreshAnalytics);
   stats=Grid(p);stats.Dock=DockStyle.Top;stats.Height=200;
   chart=new Chart {Dock=DockStyle.Fill,BackColor=Color.White};chart.ChartAreas.Add(new ChartArea("daily"));chart.Legends.Add(new Legend("legend"));p.Controls.Add(chart);stats.BringToFront();bar.BringToFront();
   if(current.Admin){p=Page("Пользователи",out bar);users=Grid(p);bar.BringToFront();Button(bar,"Зарегистрировать владельца",Register);}
  }
  void RefreshAll() {
   if(current==null)return; clock.Text=S.Clock.ToString("dd.MM.yyyy HH:mm:ss")+(running?" • идёт":" • пауза");
   status.Text="Пользователей: "+S.Users.Count+"     Кормушек: "+S.Feeders.Count+"     Всего выдано: "+S.Attempts.Sum(x=>x.Given).ToString("0.##")+" г     |     Данные сохраняются автоматически";
   var ids=new HashSet<int>(VisibleFeeders().Select(x=>x.Id));
   Bind(feeders,VisibleFeeders().Select(f=>new {f.Id,Название=f.Name,Владелец=OwnerName(f.OwnerId),Кот=CatName(f.CatId),Тип=f.Kind,Бак_г=f.Tank,Миска_г=Math.Round(f.Bowl,2),Состояние=f.Fault=="Нет"?(f.Tank==0?"Пустой бак":"Готова"):f.Fault,Метки=f.Tags}).ToList());
   Bind(cats,S.Cats.Where(x=>current.Admin||x.OwnerId==current.Id).Select(c=>new {c.Id,Имя=c.Name,Владелец=OwnerName(c.OwnerId),Норма_г=c.DailyNorm}).ToList());
   Bind(schedules,S.Schedules.Where(x=>current.Admin||x.OwnerId==current.Id).Select(x=>new {x.Id,Название=x.Name,Автор=OwnerName(x.OwnerId),Начало=x.Start.ToShortDateString(),Конец=x.End.ToShortDateString(),Кормушки=string.Join(", ",x.Feeders.Select(FeederName)),Пункты=string.Join("; ",x.Slots.Select(z=>TimeSpan.FromMinutes(z.Minute).ToString(@"hh\:mm")+" — "+z.Portion+" г"))}).ToList());
   Bind(meals,S.Meals.Where(x=>ids.Contains(x.FeederId)).OrderByDescending(x=>x.Time).Select(x=>new {x.Id,Время=x.Time,Кормушка=FeederName(x.FeederId),Кот=CatName(x.CatId),Источник=x.Source,План_г=x.Plan,Выдано_г=x.Given,Недодано_г=x.Plan-x.Given,Результат=x.Given>=x.Plan?"Выполнено":x.Given>0?"Частично":"Пропущено"}).ToList());
   Bind(notices,S.Notices.Where(x=>ids.Contains(x.FeederId)).OrderByDescending(x=>x.Time).Select(x=>new {x.Id,Время=x.Time,Кормушка=FeederName(x.FeederId),Причина=x.Text,Статус=x.Resolved?"Обработано":"Новое"}).ToList());
   Bind(logs,S.Logs.Where(x=>current.Admin||x.OwnerId==current.Id).OrderByDescending(x=>x.Time).Select(x=>new {Время=x.Time,Пользователь=x.Actor,Кормушка=FeederName(x.FeederId),Событие=x.Text}).ToList());
   if(current.Admin)Bind(users,S.Users.Select(x=>new {x.Id,Логин=x.Login,Роль=x.Admin?"Администратор":"Владелец"}).ToList());
   RefreshAnalytics();
  }
  void Register() {using(var d=new Editor("Новый владелец")){var login=d.TextField("Логин","");var pass=d.TextField("Пароль","");pass.UseSystemPasswordChar=true;d.ValidateAction=delegate{E.Register(current,login.Text,pass.Text,false);};d.ShowDialog(this);}}
  void AddFeeder() {var owners=S.Users.Where(x=>!x.Admin).ToList();if(owners.Count==0)throw new ArgumentException("Сначала зарегистрируйте владельца.");using(var d=new Editor("Новая кормушка")){var name=d.TextField("Название","");var owner=d.Choice("Владелец",owners.Select(x=>x.Login),null);var kind=d.Choice("Тип",new[]{"Дозатор","Весы и винт"},null);d.ValidateAction=delegate{E.AddFeeder(current,owners[owner.SelectedIndex].Id,name.Text,kind.Text);};d.ShowDialog(this);}}
  void EditCat(bool edit) {var old=edit?S.Cats.Single(x=>x.Id==Selected(cats)):null;using(var d=new Editor(edit?"Профиль кота":"Новый кот")){var name=d.TextField("Имя",old==null?"":old.Name);var norm=d.Number("Суточная норма, г",old==null?60:old.DailyNorm,1,2000);d.ValidateAction=delegate{if(string.IsNullOrWhiteSpace(name.Text))throw new ArgumentException("Укажите имя.");if(current.Admin || old!=null&&old.OwnerId!=current.Id)throw new ArgumentException("Нет доступа.");if(old==null){old=new Cat{Id=S.NextId++,OwnerId=current.Id};S.Cats.Add(old);}old.Name=name.Text.Trim();old.DailyNorm=norm.Value;E.Record(current,current.Id,0,"Сохранён профиль кота "+old.Name);};d.ShowDialog(this);}}
  void EditFeeder() {var f=SelectedFeeder();E.Own(current,f);var ownCats=S.Cats.Where(x=>x.OwnerId==current.Id).ToList();if(ownCats.Count==0)throw new ArgumentException("Сначала добавьте кота на вкладке «Коты».");using(var d=new Editor("Настройка кормушки")){var name=d.TextField("Название",f.Name);var cat=d.Choice("Кот",ownCats.Select(x=>x.Id+": "+x.Name),ownCats.Where(x=>x.Id==f.CatId).Select(x=>x.Id+": "+x.Name).FirstOrDefault());var tags=d.TextField("Метки через точку с запятой",f.Tags);var cap=d.Number("Вместимость бака, г",f.Capacity,10,100000);var dose=d.Number("Фиксированная доза, г (для дозатора)",f.Dose,1,1000);var rate=d.Number("Скорость винтовой подачи, г/с",f.Rate,1,100);d.ValidateAction=delegate{if(string.IsNullOrWhiteSpace(name.Text)||cap.Value<f.Tank)throw new ArgumentException("Проверьте название и вместимость.");int catId=ownCats[cat.SelectedIndex].Id;if(catId!=f.CatId&&f.Bowl>0)throw new ArgumentException("Сменить кота можно после опустошения миски.");if(f.Kind=="Дозатор"&&S.Schedules.Where(x=>x.Feeders.Contains(f.Id)).SelectMany(x=>x.Slots).Any(x=>x.Portion%dose.Value!=0))throw new ArgumentException("Новая доза несовместима с назначенным расписанием.");f.Name=name.Text.Trim();f.CatId=catId;f.Tags=tags.Text;f.Capacity=cap.Value;f.Dose=dose.Value;f.Rate=rate.Value;E.Record(current,current.Id,f.Id,"Изменены настройки кормушки");};d.ShowDialog(this);}}
  void Refill() {var f=SelectedFeeder();using(var d=new Editor("Пополнение — "+f.Name)){var n=d.Number("Добавить корма, г. Свободно: "+(f.Capacity-f.Tank),Math.Min(500,f.Capacity-f.Tank),0,100000);d.ValidateAction=delegate{E.Refill(current,f,n.Value);};d.ShowDialog(this);}}
  void Feed() {var f=SelectedFeeder();using(var d=new Editor("Ручное кормление — "+f.Name)){var n=d.Number("Порция, г"+(f.Kind=="Дозатор"?" (кратно "+f.Dose+")":""),f.Kind=="Дозатор"?f.Dose:20,1,100000);d.ValidateAction=delegate{E.Feed(current,f,n.Value);};d.ShowDialog(this);}}
  void SetFault() {var f=SelectedFeeder();using(var d=new Editor("Сценарий неисправности")){var fault=d.Choice("Неисправность (действует до ручного отключения)",new[]{"Нет","Потеря связи","Ошибка датчика","Заклинивание"},f.Fault);var jam=d.Number("Заклинивание после выдачи, г",f.JamAfter,0,10000);d.ValidateAction=delegate{E.Own(current,f);f.JamAfter=jam.Value;E.Fault(current,f,fault.Text);};d.ShowDialog(this);}}
  void EditSchedule(bool edit) {
   Schedule old=edit?S.Schedules.Single(x=>x.Id==Selected(schedules)):null;if(old!=null&&old.OwnerId!=current.Id)throw new ArgumentException("Можно редактировать только свои расписания.");
   using(var d=new Editor("Расписание кормлений")) {
    var name=d.TextField("Название",old==null?"Ежедневное":old.Name);var start=d.Date("С даты",old==null?S.Clock.Date:old.Start);var end=d.Date("По дату включительно",old==null?S.Clock.Date.AddDays(1):old.End);
    var slots=d.Multi("По одному пункту на строку: ЧЧ:ММ порция_в_граммах",old==null?"08:00 20\r\n18:00 30":string.Join("\r\n",old.Slots.Select(x=>TimeSpan.FromMinutes(x.Minute).ToString(@"hh\:mm")+" "+x.Portion)));
    var list=VisibleFeeders().ToList();var checks=d.Checks("Назначить кормушкам",list.Select(x=>x.Id+": "+x.Name),old==null?new string[0]:list.Where(x=>old.Feeders.Contains(x.Id)).Select(x=>x.Id+": "+x.Name));
    d.ValidateAction=delegate {var sc=new Schedule {Id=old==null?0:old.Id,Name=name.Text.Trim(),Start=start.Value.Date,End=end.Value.Date};foreach(string line in slots.Lines.Where(x=>!string.IsNullOrWhiteSpace(x))) {var parts=line.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);TimeSpan time;decimal portion;if(parts.Length!=2||!TimeSpan.TryParseExact(parts[0],@"hh\:mm",CultureInfo.InvariantCulture,out time)||!decimal.TryParse(parts[1],out portion))throw new ArgumentException("Пример строки: 08:00 20");sc.Slots.Add(new Slot{Minute=(int)time.TotalMinutes,Portion=portion});}foreach(int i in checks.CheckedIndices)sc.Feeders.Add(list[i].Id);E.SaveSchedule(current,sc,false);};d.ShowDialog(this);
   }
  }
  void DeleteSchedule() {var sc=S.Schedules.Single(x=>x.Id==Selected(schedules));if(sc.OwnerId!=current.Id||current.Admin)throw new ArgumentException("Нет доступа.");if(MessageBox.Show("Удалить расписание? История кормлений сохранится.","Удаление",MessageBoxButtons.YesNo)==DialogResult.Yes){S.Schedules.Remove(sc);E.Record(current,current.Id,0,"Удалено расписание "+sc.Name);}}
  void ExportSchedule() {var sc=S.Schedules.Single(x=>x.Id==Selected(schedules));if(!current.Admin&&sc.OwnerId!=current.Id)throw new ArgumentException("Нет доступа.");using(var d=new SaveFileDialog {Filter="JSON|*.json",FileName="schedule.json"})if(d.ShowDialog()==DialogResult.OK){var copy=new Schedule{Name=sc.Name,Start=sc.Start,End=sc.End,Slots=sc.Slots};File.WriteAllText(d.FileName,Storage.Json().Serialize(copy));E.Record(current,current.Id,0,"Экспортировано расписание "+sc.Name);}}
  void ImportSchedule() {using(var d=new OpenFileDialog {Filter="JSON|*.json"})if(d.ShowDialog()==DialogResult.OK){if(new FileInfo(d.FileName).Length>1000000)throw new ArgumentException("Файл слишком большой.");var sc=Storage.Json().Deserialize<Schedule>(File.ReadAllText(d.FileName));if(sc==null||sc.Slots==null||sc.Slots.Count>1000)throw new ArgumentException("Неверный файл расписания.");sc.Start=sc.Start.ToLocalTime();sc.End=sc.End.ToLocalTime();sc.Id=0;sc.Feeders=new List<int>();E.SaveSchedule(current,sc,true);MessageBox.Show("Шаблон импортирован без назначений. Владелец может выбрать кормушки через «Редактировать / назначить».");}}
  void ShowAttempts() {var m=S.Meals.Single(x=>x.Id==Selected(meals));MessageBox.Show(string.Join("\r\n",S.Attempts.Where(x=>x.MealId==m.Id).Select(x=>x.Time.ToString("dd.MM HH:mm:ss")+": "+x.Given+" / "+x.Requested+" г — "+x.Result)),"Попытки кормления #"+m.Id);}
  static string Csv(string s) {s=s??"";if(s.Length>0&&"=+-@".Contains(s[0]))s="'"+s;return "\""+s.Replace("\"","\"\"")+"\"";}
  void ExportLogs() {using(var d=new SaveFileDialog {Filter="CSV|*.csv",FileName="events.csv"})if(d.ShowDialog()==DialogResult.OK){var rows=new List<string>{"Время;Пользователь;Кормушка;Событие"};rows.AddRange(S.Logs.Where(x=>current.Admin||x.OwnerId==current.Id).Select(x=>string.Join(";",new[]{Csv(x.Time.ToString("yyyy-MM-dd HH:mm:ss")),Csv(x.Actor),Csv(FeederName(x.FeederId)),Csv(x.Text)})));File.WriteAllLines(d.FileName,rows,new System.Text.UTF8Encoding(true));E.Record(current,current.Id,0,"Экспортирован журнал событий");}}
  void RefreshAnalytics() {
   if(from==null||stats==null)return;var start=from.Value.Date;var finish=to.Value.Date.AddDays(1);if(finish<=start||finish-start>TimeSpan.FromDays(366))return;
   var ownCats=S.Cats.Where(x=>current.Admin||x.OwnerId==current.Id).ToList();var ids=new HashSet<int>(VisibleFeeders().Select(x=>x.Id));
   Bind(stats,ownCats.Select(c=>new {c.Id,Кот=c.Name,Норма_г_в_день=c.DailyNorm,План_г=S.Meals.Where(m=>m.CatId==c.Id&&m.Time>=start&&m.Time<finish).Sum(m=>m.Plan),Выдано_г=S.Attempts.Where(a=>a.Time>=start&&a.Time<finish&&S.Meals.Any(m=>m.Id==a.MealId&&m.CatId==c.Id)).Sum(a=>a.Given),Съедено_г=Math.Round(S.Eating.Where(e=>e.CatId==c.Id&&e.Time>=start&&e.Time<finish).Sum(e=>e.Grams),2),Неполных_кормлений=S.Meals.Count(m=>m.CatId==c.Id&&m.Time>=start&&m.Time<finish&&m.Given<m.Plan)}).ToList());
   chart.Series.Clear();foreach(var title in new[]{"План","Выдано","Съедено"})chart.Series.Add(new Series(title){ChartType=SeriesChartType.Column});
   for(var day=start;day<finish;day=day.AddDays(1)){var next=day.AddDays(1);string label=day.ToString("dd.MM");chart.Series[0].Points.AddXY(label,S.Meals.Where(m=>ids.Contains(m.FeederId)&&m.Time>=day&&m.Time<next).Sum(m=>m.Plan));chart.Series[1].Points.AddXY(label,S.Attempts.Where(a=>a.Time>=day&&a.Time<next&&S.Meals.Any(m=>m.Id==a.MealId&&ids.Contains(m.FeederId))).Sum(a=>a.Given));chart.Series[2].Points.AddXY(label,S.Eating.Where(e=>ids.Contains(e.FeederId)&&e.Time>=day&&e.Time<next).Sum(e=>e.Grams));}
   chart.ChartAreas[0].AxisY.Title="Граммы";
  }
 }
}

