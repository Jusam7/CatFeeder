using System;
using System.Drawing;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;


namespace CatFeeder {
 static class Program {
  [STAThread] static void Main(string[] args) {
   if(args.Contains("--test")) { Tests.Run(); return; }
   Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
   if(args.Contains("--demo")||args.Contains("--demo-admin")) {
    var demo=new State();var de=new Engine(demo);var da=de.Register(null,"demo-admin","demo-admin",true);var du=de.Register(da,"demo-owner","demo-owner",false);
    var cat=new Cat {Id=demo.Allocate(demo.Cats,x=>x.Id),OwnerId=du.Id,Name="Барсик",DailyNorm=60};demo.Cats.Add(cat);
    var f=de.AddFeeder(da,du.Id,"Кухня","Дозатор");f.CatId=cat.Id;de.Refill(du,f,500);
    var f2=de.AddFeeder(da,du.Id,"Гостиная","Весы и винт");f2.CatId=cat.Id;de.Refill(du,f2,120);de.Feed(du,f,20);
    var sc=new Schedule{Name="Утро и вечер",Start=demo.Clock.Date,End=demo.Clock.Date.AddDays(1)};sc.Feeders.Add(f.Id);sc.Slots.Add(new Slot{Minute=480,Portion=20});sc.Slots.Add(new Slot{Minute=1080,Portion=30});de.SaveSchedule(du,sc,false);
    Application.Run(new MainForm(de,null,args.Contains("--demo-admin")?da:du,true));return;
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
 internal static class Theme {
  internal static readonly Color Canvas=Color.FromArgb(240,245,247), White=Color.White,
   Ink=Color.FromArgb(22,42,51), Muted=Color.FromArgb(76,99,110), Accent=Color.FromArgb(0,104,97),
   Dark=Color.FromArgb(19,47,56), Line=Color.FromArgb(216,227,232), Selected=Color.FromArgb(215,237,233);
  internal static Button ActionButton(string text,bool primary) {
   var b=new Button {Text=text,AutoSize=true,MinimumSize=new Size(0,34),Padding=new Padding(8,0,8,0),
    Margin=new Padding(0,0,8,4),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
    BackColor=primary?Accent:White,ForeColor=primary?White:Ink,Cursor=Cursors.Hand};
   b.FlatAppearance.BorderColor=primary?Accent:Line;
   b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(0,83,78):Selected;
   return b;
  }
 }
 public class Editor:Form {
  FlowLayoutPanel body=new FlowLayoutPanel(); public Action ValidateAction;
  public Editor(string title) {
   Text=title; ClientSize=new Size(565,540); MinimumSize=new Size(570,210); StartPosition=FormStartPosition.CenterParent;
   Font=new Font("Segoe UI",10); ForeColor=Theme.Ink; BackColor=Theme.White; MinimizeBox=false; MaximizeBox=false;
   var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty};
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
   body.Dock=DockStyle.Fill; body.FlowDirection=FlowDirection.TopDown; body.WrapContents=false; body.AutoScroll=true;
   body.Padding=new Padding(18);body.Margin=Padding.Empty;layout.Controls.Add(body,0,0);
   var footer=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.RightToLeft,
    BackColor=Theme.Canvas,Padding=new Padding(10),Margin=Padding.Empty};
   var ok=Theme.ActionButton("Сохранить",true); var cancel=Theme.ActionButton("Отмена",false);cancel.DialogResult=DialogResult.Cancel;
   ok.Click+=delegate {try {if(ValidateAction!=null) ValidateAction(); DialogResult=DialogResult.OK; Close();} catch(Exception ex) {MessageBox.Show(this,ex.Message,"Проверьте данные");}};
   footer.Controls.Add(ok); footer.Controls.Add(cancel);layout.Controls.Add(footer,0,1);Controls.Add(layout);AcceptButton=ok;CancelButton=cancel;
   Load+=delegate {
    int fields=body.Controls.Cast<Control>().Sum(c=>Math.Max(c.Height,c.PreferredSize.Height)+c.Margin.Vertical);
    var screen=Screen.FromControl(Owner??this).WorkingArea;
    ClientSize=new Size(ClientSize.Width,Math.Max(183,Math.Min(580,Math.Min(screen.Height-70,fields+94))));
    var bounds=Owner!=null&&Owner.Visible?Owner.Bounds:screen;
    Location=new Point(Math.Max(screen.Left,Math.Min(screen.Right-Width,bounds.Left+(bounds.Width-Width)/2)),
      Math.Max(screen.Top,Math.Min(screen.Bottom-Height,bounds.Top+(bounds.Height-Height)/2)));
   };
  }
  void Label(string text) {body.Controls.Add(new Label {Text=text,AutoSize=true,MaximumSize=new Size(510,0),Margin=new Padding(0,8,0,3)});}
  public void Meter(string label,decimal value,decimal total,string unit) {
   Label(label+"   "+value.ToString("0.##")+" из "+total.ToString("0.##")+" "+unit);
   int percent=total<=0?0:(int)Math.Max(0,Math.Min(100,value/total*100));
   body.Controls.Add(new ProgressBar{Width=500,Height=12,Value=percent,AccessibleName=label});
  }
  public TextBox TextField(string label,string value) { Label(label); var c=new TextBox {Text=value,Width=510}; body.Controls.Add(c); return c; }
  public TextBox Multi(string label,string value) {var c=TextField(label,value); c.Multiline=true;c.Height=100;c.ScrollBars=ScrollBars.Vertical;return c;}
  public NumericUpDown Number(string label,decimal value,decimal min,decimal max) {Label(label);var c=new NumericUpDown {Minimum=min,Maximum=max,Value=Math.Max(min,Math.Min(max,value)),Width=200,DecimalPlaces=0};body.Controls.Add(c);return c;}
  public ComboBox Choice(string label,IEnumerable<string> items,string selected) {Label(label);var c=new ComboBox {Width=510,DropDownStyle=ComboBoxStyle.DropDownList};c.Items.AddRange(items.Cast<object>().ToArray());if(c.Items.Count>0)c.SelectedIndex=0;if(selected!=null)c.SelectedItem=selected;body.Controls.Add(c);return c;}
  public DateTimePicker Date(string label,DateTime value) {Label(label);var c=new DateTimePicker {Value=value,Format=DateTimePickerFormat.Short,Width=200};body.Controls.Add(c);return c;}
  public CheckedListBox Checks(string label,IEnumerable<string> items,IEnumerable<string> selected) {Label(label);var c=new CheckedListBox {Width=510,Height=105,CheckOnClick=true};foreach(var v in items)c.Items.Add(v,selected.Contains(v));body.Controls.Add(c);return c;}
 }
 internal sealed class DailyChart : Control {
  readonly Color[] colors={Color.FromArgb(72,113,139),Theme.Accent,Color.FromArgb(181,111,42)};
  string[] days=new string[0];decimal[][] values=new decimal[0][];
  string message="Нет данных за выбранный период.";
  internal DailyChart() {DoubleBuffered=true;ResizeRedraw=true;BackColor=Theme.White;AccessibleName="План, выдача и поедание по дням";}
  internal void SetValues(string[] labels,decimal[][] data,string emptyMessage) {
   days=labels; values=data; message=emptyMessage;Invalidate();
  }
  protected override void OnPaint(PaintEventArgs e) {
   base.OnPaint(e);var g=e.Graphics;
   if(Width<170||Height<100)return;
   var top=new Rectangle(14,3,Width-28,28);TextRenderer.DrawText(g,AccessibleName,Font,top,Theme.Ink,
    TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
   if(days.Length==0||!values.Any(v=>v.Any(x=>x>0))) {
    TextRenderer.DrawText(g,message,Font,new Rectangle(14,37,Width-28,36),Theme.Muted,
     TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    return;
   }
   var legend=new[]{"План","Выдано","Съедено"};
   int legendX=Math.Max(14,Width-290);
   for(int j=0;j<3;j++) {
    using(var brush=new SolidBrush(colors[j]))g.FillRectangle(brush,legendX+j*91,35,10,10);
    TextRenderer.DrawText(g,legend[j],Font,new Point(legendX+j*91+13,31),Theme.Muted);
   }
   float x0=65,x1=Width-17,y0=54,y1=Height-29;
   decimal max=values.Max(v=>v.Max());
   decimal step=(decimal)Math.Pow(10,Math.Floor(Math.Log10((double)(max/3))));
   decimal scaled=max/3/step;
   step*=scaled<=1?1:scaled<=2?2:scaled<=5?5:10;
   decimal upper=step*3;
   using(var pen=new Pen(Theme.Line))for(int j=0;j<=3;j++) {
    float y=y1-(y1-y0)*j/3;
    g.DrawLine(pen,x0,y,x1,y);
    TextRenderer.DrawText(g,(step*j).ToString("0.##")+" г",Font,new Rectangle(2,(int)y-9,59,18),Theme.Muted,
     TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
   }
   float width=(x1-x0)/days.Length,bar=Math.Max(0.35f,Math.Min(26,width*0.22f));
   int every=Math.Max(1,(int)Math.Ceiling(54/width));
   for(int i=0;i<days.Length;i++) {
    float mid=x0+width*(i+0.5f);
    if(i%every==0)TextRenderer.DrawText(g,days[i],Font,new Rectangle((int)mid-25,(int)y1+3,50,21),Theme.Muted,
     TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    for(int j=0;j<3;j++) {
     float h=(float)(values[i][j]/upper)*(y1-y0);if(h<=0)continue;
     using(var brush=new SolidBrush(colors[j]))g.FillRectangle(brush,mid+(j-1.5f)*bar,y1-h,bar,h);
    }
   }
  }
 }
 public class MainForm:Form {
  Engine E; State S {get{return E.S;}} string path; User current; Timer timer=new Timer(); bool running, testView; readonly bool demo;
  Label identity=new Label(); Label clock=new Label(); Label status=new Label(); TabControl tabs=new TabControl();
  TableLayoutPanel shell; OverviewPanel overview; TextBox feederFind, catFind, userFind;
  DataGridView simulation,feeders,cats,schedules,meals,notices,logs,users,stats; DailyChart chart; DateTimePicker from,to; ComboBox speed;
  public MainForm(Engine engine,string file,User initial=null,bool demoMode=false) {
   E=engine;path=file;demo=demoMode;Text="Кормушки • управление и симуляция";ClientSize=new Size(1220,740);MinimumSize=new Size(950,620);StartPosition=FormStartPosition.CenterScreen;Font=new Font("Segoe UI",10);BackColor=Theme.Canvas;ForeColor=Theme.Ink;AutoScaleMode=AutoScaleMode.Dpi;
   timer.Interval=1000;timer.Tick+=delegate {if(!running)return;try{E.Advance(S.Speed);Save();RefreshAll();}catch(Exception ex){running=false;MessageBox.Show(ex.Message,"Симуляция остановлена");}};
   Disposed+=delegate {timer.Dispose();};
   Shown+=delegate {if(testView)return;if(initial==null)Login();else{current=initial;Build();RefreshAll();timer.Start();}}; FormClosing+=delegate(object sender,FormClosingEventArgs ev){timer.Stop();try{Save();}catch(Exception ex){ev.Cancel=true;timer.Start();MessageBox.Show("Не удалось сохранить данные: "+ex.Message);}};
  }
  void Save() {if(path!=null)Storage.Save(S,path);}
  internal void ValidateView(User user) {
   testView=true;current=user; Build(); RefreshAll(); if(!Visible)Show(); PerformLayout();Application.DoEvents();
   foreach(TabPage page in tabs.TabPages) {
    tabs.SelectedTab=page;page.CreateControl();page.PerformLayout();Application.DoEvents();
    var layout=(TableLayoutPanel)page.Controls[0];layout.PerformLayout();
    var bar=layout.GetControlFromPosition(0,0);var content=layout.GetControlFromPosition(0,1);
    if(bar==null||content==null||(bar.Visible&&content.Top<bar.Bottom)||content.Height<=0)throw new Exception("Tab layout: "+page.Text+" ("+page.ClientSize+", "+(bar==null?"no bar":bar.Bounds.ToString())+", "+(content==null?"no content":content.Bounds.ToString())+")");
   }
   foreach(var grid in new[]{feeders,cats,schedules,meals,notices,logs,users,stats,simulation}) {
    if(grid==null)continue;
    if(!grid.Columns.Contains("RowNumber") || grid.Columns["RowNumber"].DisplayIndex!=0)
     throw new Exception("Missing row number column");
    foreach(DataGridViewRow row in grid.Rows)
     if(Convert.ToString(row.Cells["RowNumber"].FormattedValue)!=(row.Index+1).ToString())
      throw new Exception("Incorrect visible row number");
   }
   if(tabs.TabPages.Count!=9)throw new Exception("Missing application tabs: "+tabs.TabPages.Count);
   timer.Stop();
  }
  internal DataGridView ViewGrid(string name) {return name=="Симуляция"?simulation:name=="Кормушки"?feeders:name=="Коты"?cats:name=="Пользователи"?users:null;}
  internal void RefreshViewForTests() { RefreshAll(); }
  internal DataGridView SetAnalyticsPeriodForTests(DateTime start,DateTime end) {
   from.Value=start;to.Value=end;RefreshAnalytics();
   return stats;
  }
  internal void SearchForTests(string tab,string query) {
   var field=tab=="Кормушки"?feederFind:tab=="Коты"?catFind:userFind;
   field.Text=query;
  }
  internal void SwitchDemoRole() {
   if(!demo)return;
   var target=S.Users.FirstOrDefault(u=>u.Admin!=current.Admin&&u.Login==(current.Admin?"demo-owner":"demo-admin"));
   if(target==null)return;
   running=false;current=target;Build();RefreshAll();
  }
  void Execute(Action a) {timer.Stop();try{a();Save();RefreshAll();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Действие не выполнено",MessageBoxButtons.OK,MessageBoxIcon.Warning);}finally{if(!IsDisposed)timer.Start();}}
  void Login() {
   var previous=current;bool wasRunning=running;running=false;timer.Stop();
   using(var d=new Editor("Вход в CatFeeder")) {
    var mode=d.Choice("Действие",new[]{"Войти","Зарегистрироваться как владелец"},null);
    var submit=(Button)d.AcceptButton;submit.Text="Войти";
    mode.SelectedIndexChanged+=delegate {submit.Text=mode.SelectedIndex==0?"Войти":"Регистрация";};
    var login=d.TextField("Логин","");var password=d.TextField("Пароль","");password.UseSystemPasswordChar=true;
    d.ValidateAction=delegate {
     if(mode.SelectedIndex==1) {
      int logs=S.Logs.Count;
      var owner=E.Register(null,login.Text,password.Text,false);
      try { Save(); } catch { S.Users.Remove(owner); S.Logs.RemoveRange(logs,S.Logs.Count-logs); throw; }
      current=owner;return;
     }
     var u=S.Users.FirstOrDefault(x=>string.Equals(x.Login,login.Text.Trim(),StringComparison.OrdinalIgnoreCase));if(u==null||!Passwords.Check(u,password.Text))throw new ArgumentException("Неверный логин или пароль.");current=u;};
    if(d.ShowDialog(this)!=DialogResult.OK) {
     if(previous==null) Close(); else {running=wasRunning;timer.Start();}
     return;
    }
   }
   Build();RefreshAll();timer.Start();
  }
  Button Button(FlowLayoutPanel panel,string text,Action action,bool primary=false) {
   var b=Theme.ActionButton(text,primary);b.Click+=delegate {Execute(action);};panel.Controls.Add(b);return b;
  }
  static TableLayoutPanel Vertical(params RowStyle[] rows) {
   var p=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=rows.Length,
    Margin=Padding.Empty,Padding=Padding.Empty,GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
   p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   foreach(var row in rows) p.RowStyles.Add(row);
   return p;
  }
  DataGridView Grid(Control host,string empty) {
   var g=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=false,AllowUserToAddRows=false,
    AllowUserToDeleteRows=false,AllowUserToResizeRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
    SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,RowHeadersVisible=false,
    BackgroundColor=Theme.White,BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,
    EnableHeadersVisualStyles=false,GridColor=Theme.Line,ColumnHeadersHeight=40,
    ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,Margin=Padding.Empty};
   g.RowTemplate.Height=36;
   // Row positions reflect the current filter and sort, including after a refresh.
   g.CellFormatting+=delegate(object sender,DataGridViewCellFormattingEventArgs e) {
    if(e.RowIndex>=0 && e.ColumnIndex>=0 && g.Columns[e.ColumnIndex].Name=="RowNumber") {
     e.Value=(e.RowIndex+1).ToString();e.FormattingApplied=true;
    }
   };
   g.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle {Font=Font,BackColor=Theme.Dark,ForeColor=Theme.White,
    SelectionBackColor=Theme.Dark,SelectionForeColor=Theme.White,Padding=new Padding(8,0,4,0)};
   g.DefaultCellStyle=new DataGridViewCellStyle {Font=Font,BackColor=Theme.White,ForeColor=Theme.Ink,SelectionBackColor=Theme.Selected,
    SelectionForeColor=Theme.Ink,Padding=new Padding(8,0,4,0),NullValue="—"};
   g.AlternatingRowsDefaultCellStyle.Font=Font;g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(247,251,251);
   g.CellFormatting+=delegate(object sender,DataGridViewCellFormattingEventArgs e) {
    if(e.RowIndex<0||g.Columns[e.ColumnIndex].Name!="Состояние")return;
    var state=e.Value as string;
    if(state=="Готова")e.CellStyle.ForeColor=Theme.Accent;
    else if(state=="Мало корма"||state=="Кот не назначен")e.CellStyle.ForeColor=Color.FromArgb(117,71,7);
    else e.CellStyle.ForeColor=Color.FromArgb(139,44,55);
   };
   g.Paint+=delegate(object sender,PaintEventArgs paint) {
    if(g.Rows.Count==0 && g.ClientSize.Width>30 && g.ClientSize.Height>g.ColumnHeadersHeight+40)
     TextRenderer.DrawText(paint.Graphics,g.Tag as string??empty,g.Font,new Rectangle(14,g.ColumnHeadersHeight+14,g.ClientSize.Width-28,32),
       Theme.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
   };
   var layout=host as TableLayoutPanel;
   if(layout!=null) layout.Controls.Add(g,0,0); else host.Controls.Add(g);
   return g;
  }
  TextBox FindBox(FlowLayoutPanel bar,string label) {
   var text=new Label {Text=label,Height=34,AutoSize=false,Width=55,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(8,0,0,0)};
   var field=new TextBox {Width=150,Margin=new Padding(0,6,0,0),AccessibleName=label,MaxLength=150};
   bar.Controls.Add(text);bar.Controls.Add(field);field.TextChanged+=delegate{RefreshLists();};return field;
  }
  static bool Matches(TextBox field,params string[] values) {
   var filter=field==null?"":field.Text.Trim();
   return filter.Length==0 || values.Any(value=>value!=null&&value.IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0);
  }
  internal void SelectPage(string name) {
   var page=tabs.TabPages.Cast<TabPage>().FirstOrDefault(p=>p.Text==name);
   if(page!=null)tabs.SelectedTab=page;
  }
  void OpenFeeder(Feeder f) {
   feederFind.Clear();SelectPage("Кормушки");
   var row=feeders.Rows.Cast<DataGridViewRow>().FirstOrDefault(r=>RowId(r)==f.Id);
   if(row==null)return;
   feeders.ClearSelection();feeders.CurrentCell=row.Cells["Название"];row.Selected=true;feeders.Focus();
  }
  Panel Page(string title,out FlowLayoutPanel bar) {
   var p=new TabPage(title){BackColor=Theme.White,Padding=new Padding(10)};tabs.TabPages.Add(p);
   var layout=Vertical(new RowStyle(SizeType.AutoSize),new RowStyle(SizeType.Percent,100));p.Controls.Add(layout);
   bar=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,MinimumSize=new Size(0,10),
    Padding=new Padding(0,2,0,6),Margin=Padding.Empty,BackColor=Theme.White};
   var panel=new Panel {Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Theme.White};
   layout.Controls.Add(bar,0,0);layout.Controls.Add(panel,0,1);return panel;
  }
  internal static string[] Numbered(IEnumerable<string> names) {
   return names.Select((name,index)=>(index+1)+": "+name).ToArray();
  }
  internal static string EventText(string text) {
   // Older journals embedded database IDs in these two system messages.
   return System.Text.RegularExpressions.Regex.Replace(text??"",@"^(Кормление|Просмотрено уведомление|Закрыто уведомление) [#№][0-9]+(?=:|$)","$1");
  }
  static string Header(string name) {return name.Replace("_г_в_день",", г/день").Replace("_г",", г").Replace('_',' ');}
  void Bind<T>(DataGridView grid,IList<T> data) {
   int? id=RowId(grid.CurrentRow);int scrolled=grid.FirstDisplayedScrollingRowIndex;
   string sort=grid.SortedColumn==null?null:grid.SortedColumn.Name;var order=grid.SortOrder;
   grid.SuspendLayout();
   try {
    var fields=TypeDescriptor.GetProperties(typeof(T)).Cast<PropertyDescriptor>().ToArray();
    if(grid.Columns.Count==0) foreach(var field in fields) {
     bool numeric=field.PropertyType==typeof(int)||field.PropertyType==typeof(decimal)||field.PropertyType==typeof(double);
     bool wide=field.Name=="Название"||field.Name=="Имя"||field.Name=="Событие"||field.Name=="Причина"||field.Name=="Пункты";
     var c=new DataGridViewTextBoxColumn {Name=field.Name,HeaderText=Header(field.Name),Visible=field.Name!="Id",
      ValueType=field.PropertyType,MinimumWidth=numeric?76:wide?130:96,FillWeight=numeric?65:wide?170:105,
      SortMode=DataGridViewColumnSortMode.Automatic};
     if(numeric){c.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;c.DefaultCellStyle.Format="0.##";}
     if(field.PropertyType==typeof(DateTime)) {c.MinimumWidth=148;c.DefaultCellStyle.Format="dd.MM.yyyy HH:mm:ss";}
     grid.Columns.Add(c);
    }
    if(!grid.Columns.Contains("RowNumber")) {
     var number=new DataGridViewTextBoxColumn {Name="RowNumber",HeaderText="№",
      SortMode=DataGridViewColumnSortMode.NotSortable,AutoSizeMode=DataGridViewAutoSizeColumnMode.None,Width=64};
     number.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
     grid.Columns.Add(number);number.DisplayIndex=0;
    }
    grid.Rows.Clear();
    foreach(var item in data)grid.Rows.Add(fields.Select(field=>field.GetValue(item)).ToArray());
    if(sort!=null && order!=SortOrder.None && grid.Rows.Count>0) grid.Sort(grid.Columns[sort],
      order==SortOrder.Ascending?ListSortDirection.Ascending:ListSortDirection.Descending);
    var selected=id.HasValue?grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(row=>RowId(row)==id):null;
    grid.ClearSelection();
    if(grid.Rows.Count>0){
     if(selected==null)selected=grid.Rows[0];
     var cell=selected.Cells.Cast<DataGridViewCell>().First(c=>c.Visible);
     grid.CurrentCell=cell;selected.Selected=true;
     if(scrolled>=0 && scrolled<grid.Rows.Count && grid.IsHandleCreated)grid.FirstDisplayedScrollingRowIndex=scrolled;
    }
   } finally {grid.ResumeLayout();grid.Invalidate();}
  }
  static int? RowId(DataGridViewRow row) {
   if(row==null||row.DataGridView==null||!row.DataGridView.Columns.Contains("Id")||row.Cells["Id"].Value==null)return null;
   return Convert.ToInt32(row.Cells["Id"].Value);
  }
  int Selected(DataGridView g) {var id=RowId(g.CurrentRow);if(!id.HasValue)throw new ArgumentException("Выберите строку таблицы.");return id.Value;}
  Feeder SelectedFeeder() {return S.Feeders.Single(x=>x.Id==Selected(simulation!=null && tabs.SelectedTab.Text=="Симуляция"?simulation:feeders));}
  IEnumerable<Feeder> VisibleFeeders() {return S.Feeders.Where(x=>!x.Archived && (current.Admin||x.OwnerId==current.Id||x.Guests.Contains(current.Id)));}
  string FeederName(int id) {var f=S.Feeders.FirstOrDefault(x=>x.Id==id);return f==null?"—":f.Name;}
  string CatName(int id) {var c=S.Cats.FirstOrDefault(x=>x.Id==id);return c==null?"Не назначен":c.Name;}
  string OwnerName(int id) {var u=S.Users.FirstOrDefault(x=>x.Id==id);return u==null?"Система":u.Login;}
  void Build() {
   running=false;E.Activate(current);simulation=null;
   E.ConfirmLimit=message=>MessageBox.Show(this,message,"Превышение суточной нормы",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
   SuspendLayout();
   if(shell!=null){Controls.Remove(shell);shell.Dispose();}
   users=null;speed=null;feederFind=catFind=userFind=null;
   shell=Vertical(new RowStyle(SizeType.AutoSize),new RowStyle(SizeType.Percent,100),new RowStyle(SizeType.AutoSize));
   Controls.Add(shell);
   tabs=new TabControl {Dock=DockStyle.Fill,Margin=new Padding(14,12,14,10),SizeMode=TabSizeMode.Fixed,
    ItemSize=new Size(101,34),DrawMode=TabDrawMode.OwnerDrawFixed};
   tabs.DrawItem+=delegate(object sender,DrawItemEventArgs e) {
    bool active=e.Index==tabs.SelectedIndex;var bounds=tabs.GetTabRect(e.Index);
    using(var brush=new SolidBrush(active?Theme.Selected:Theme.Canvas))e.Graphics.FillRectangle(brush,bounds);
    TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,Font,bounds,active?Theme.Accent:Theme.Ink,
     TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
    if(active)using(var brush=new SolidBrush(Theme.Accent))e.Graphics.FillRectangle(brush,bounds.Left,bounds.Bottom-3,bounds.Width,3);
    if((e.State&DrawItemState.Focus)!=0) e.DrawFocusRectangle();
   };
   shell.Controls.Add(tabs,0,1);
   var header=Vertical(new RowStyle(SizeType.Absolute,68),new RowStyle(SizeType.AutoSize));
   header.BackColor=Theme.Dark; header.AutoSize=true;
   var brand=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty,Padding=new Padding(16,0,16,0)};
   brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,65));brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
   var title=new Label {Text="CatFeeder  |  Кормушки для котов",Dock=DockStyle.Fill,ForeColor=Theme.White,
    Font=new Font("Segoe UI",17,FontStyle.Bold),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
   identity=new Label {Text=current.Login+"  ·  "+(current.Admin?"Администратор":"Владелец"),Dock=DockStyle.Fill,
    ForeColor=Theme.White,TextAlign=ContentAlignment.MiddleRight,AutoEllipsis=true};
   brand.Controls.Add(title,0,0);brand.Controls.Add(identity,1,0);header.Controls.Add(brand,0,0);
   var head=new FlowLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,Padding=new Padding(16,2,10,8),Margin=Padding.Empty,BackColor=Theme.Dark};
   var switchUser=Theme.ActionButton(demo?(current.Admin?"Демо: к владельцу":"Демо: к администратору"):"Сменить пользователя",false);
   switchUser.Click+=delegate {if(demo)SwitchDemoRole();else Login();};head.Controls.Add(switchUser);
   clock=new Label {Width=240,Height=34,ForeColor=Theme.White,TextAlign=ContentAlignment.MiddleLeft};head.Controls.Add(clock);
   header.Controls.Add(head,0,1);shell.Controls.Add(header,0,0);
   status=new Label {Dock=DockStyle.Fill,Height=36,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,
    Padding=new Padding(16,0,10,0),Margin=Padding.Empty,BackColor=Theme.Selected,ForeColor=Theme.Ink};shell.Controls.Add(status,0,2);
   FlowLayoutPanel bar;var p=Page("Обзор",out bar);bar.MinimumSize=Size.Empty;bar.Padding=Padding.Empty;bar.Visible=false;
   overview=new OverviewPanel(current.Admin,demo,OpenFeeder,
    delegate {if(current.Admin)Execute(Register);else SelectPage("Кормушки");},
    delegate {if(current.Admin)Execute(AddFeeder);else SelectPage("Расписания");});
   p.Controls.Add(overview);
   p=Page("Кормушки",out bar);
   feeders=Grid(p,current.Admin?"Здесь появятся добавленные кормушки.":"У тебя пока нет кормушек. Нажми «Добавить кормушку».");
   Button(bar,"Добавить кормушку",AddFeeder,current.Admin);
   if(current.Admin)Button(bar,"Передать владельцу",Transfer);
   if(!current.Admin) {
    Button(bar,"Настроить",EditFeeder);Button(bar,"Покормить",Feed,true);
    Button(bar,"Доступ",Share);Button(bar,"Отвязать кота",delegate{Detach(false);});
    Button(bar,"В архив",delegate{Detach(true);});
   }
   feederFind=FindBox(bar,"Поиск");
   p=Page("Коты",out bar);cats=Grid(p,current.Admin?"Здесь появятся профили, которые добавят владельцы.":"Здесь появятся коты. Нажми «Добавить кота», чтобы создать профиль.");
   if(!current.Admin){Button(bar,"Добавить кота",delegate{EditCat(false);},true);Button(bar,"Редактировать",delegate{EditCat(true);});Button(bar,"В архив",ArchiveCat);}
   catFind=FindBox(bar,"Поиск");
   p=Page("Расписания",out bar);schedules=Grid(p,"Расписаний пока нет.");
   if(!current.Admin){Button(bar,"Создать",delegate{EditSchedule(false);},true);Button(bar,"Редактировать / назначить",delegate{EditSchedule(true);});Button(bar,"Пауза / включить",ToggleSchedule);Button(bar,"Удалить",DeleteSchedule);}
   Button(bar,"Импорт JSON",ImportSchedule);Button(bar,"Экспорт JSON",ExportSchedule);
   p=Page("Кормления",out bar);meals=Grid(p,"История кормлений пока пуста.");Button(bar,"Показать попытки",ShowAttempts);if(!current.Admin)Button(bar,"Выдать остаток",delegate{
    var m=S.Meals.Single(x=>x.Id==Selected(meals));E.CheckRetry(current,m);
    if(MessageBox.Show(this,"Кормление "+m.Time.ToString("dd.MM HH:mm")+". Выдано сегодня "+E.Issued(m.CatId,S.Clock.Date,true)+" г. Выдать остаток "+(m.Plan-m.Given)+" г?","Повтор",MessageBoxButtons.YesNo)==DialogResult.Yes)E.Retry(current,m);
   });
   p=Page("Уведомления",out bar);notices=Grid(p,"Уведомлений нет.");if(!current.Admin){
    Button(bar,"Прочитано",delegate{E.ReadNotice(current,S.Notices.Single(x=>x.Id==Selected(notices)),false);});
    Button(bar,"Закрыть",delegate{E.ReadNotice(current,S.Notices.Single(x=>x.Id==Selected(notices)),true);});
   }
   p=Page("Журнал",out bar);logs=Grid(p,"Записей в журнале пока нет.");Button(bar,"Экспорт CSV",ExportLogs);
   p=Page("Аналитика",out bar);
   from=new DateTimePicker {Format=DateTimePickerFormat.Short,Width=125,Value=S.Clock.Date.AddDays(-6)};to=new DateTimePicker {Format=DateTimePickerFormat.Short,Width=125,Value=S.Clock.Date};bar.Controls.Add(new Label{Text="С",AutoSize=true,Padding=new Padding(4,8,0,0)});bar.Controls.Add(from);bar.Controls.Add(new Label{Text="по",AutoSize=true,Padding=new Padding(4,8,0,0)});bar.Controls.Add(to);Button(bar,"Показать",RefreshAnalytics,true);
   var analytics=Vertical(new RowStyle(SizeType.Percent,42),new RowStyle(SizeType.Percent,58));p.Controls.Add(analytics);
   stats=Grid(analytics,"Нет профилей котов для расчёта.");
   chart=new DailyChart {Dock=DockStyle.Fill,Margin=new Padding(0,8,0,0)};analytics.Controls.Add(chart,0,1);
   if(current.Admin){p=Page("Пользователи",out bar);users=Grid(p,"Пользователей пока нет.");Button(bar,"Зарегистрировать владельца",Register,true);userFind=FindBox(bar,"Поиск");}
   if(!current.Admin) {
    p=Page("Симуляция",out bar);
    simulation=Grid(p,"Сначала добавьте собственную кормушку.");
    Button(bar,"Пуск / пауза",delegate{running=!running;E.Record(current,current.Id,0,running?"Симуляция запущена":"Симуляция приостановлена");},true);
    Button(bar,"+1 час",delegate{E.Advance(3600);});
    speed=new ComboBox {Width=76,Margin=new Padding(3,5,4,4),DropDownStyle=ComboBoxStyle.DropDownList};speed.Items.AddRange(new object[]{1,60,720,3600});speed.SelectedItem=S.Speed;bar.Controls.Add(speed);
    speed.SelectedIndexChanged+=delegate{if(speed.SelectedItem!=null)Execute(delegate{E.SetSpeed(Convert.ToInt32(speed.SelectedItem));E.Record(current,current.Id,0,"Скорость симуляции: ×"+S.Speed);});};
    bar.Controls.Add(new Label {Text="× скорость",AutoSize=true,ForeColor=Theme.Ink,Padding=new Padding(0,8,0,0)});
    Button(bar,"Пополнить бак",Refill);Button(bar,"Сценарий",SetFault);Button(bar,"Обслуживание",ServiceFeeder);
   }
   if(simulation!=null) {
    tabs.SelectedIndexChanged+=delegate {
     if(tabs.SelectedTab==null)return;
     if(tabs.SelectedTab.Text=="Симуляция")SyncSelection(feeders,simulation);
     if(tabs.SelectedTab.Text=="Кормушки")SyncSelection(simulation,feeders);
    };
   }
   ResumeLayout(true);
  }
  static void SyncSelection(DataGridView source,DataGridView target) {
   int? id=RowId(source.CurrentRow);
   if(!id.HasValue)return;
   var row=target.Rows.Cast<DataGridViewRow>().FirstOrDefault(x=>RowId(x)==id);
   if(row!=null) {target.CurrentCell=row.Cells["Название"];row.Selected=true;}
  }
  void RefreshAll() {
   if(current==null)return; clock.Text=current.Admin?"Время индивидуально":S.Clock.ToString("dd.MM.yyyy HH:mm:ss")+(running?"  ·  идёт":"  ·  пауза");
   status.Text="Пользователей: "+S.Users.Count+"     Кормушек: "+S.Feeders.Count+"     Всего выдано: "+S.Meals.Where(x=>!x.Pending).Sum(x=>x.Given).ToString("0.##")+" г     |     "+(demo?"Деморежим: без сохранения":"Данные сохраняются автоматически");
   var ids=new HashSet<int>(S.Feeders.Where(x=>current.Admin||x.OwnerId==current.Id).Select(x=>x.Id));
   RefreshLists();
   overview.UpdateState(S,current,VisibleFeeders().ToList(),S.Cats.Count(c=>!c.Archived && (current.Admin||c.OwnerId==current.Id)));
   Bind(schedules,S.Schedules.Where(x=>current.Admin||x.OwnerId==current.Id).Select(x=>new {x.Id,Название=x.Name,Автор=OwnerName(x.OwnerId),Статус=x.Paused?"Пауза":x.Feeders.Count==0?"Шаблон":"Включено",Дни=string.Join(" ",Week.Where((d,i)=>(x.Days&(1<<i))!=0)),Начало=x.Start.ToShortDateString(),Конец=x.End.ToShortDateString(),Кормушки=string.Join(", ",Numbered(x.Feeders.Select(FeederName))),Пункты=string.Join("; ",x.Slots.Select(z=>TimeSpan.FromMinutes(z.Minute).ToString(@"hh\:mm")+" — "+z.Portion+" г"))}).ToList());
   Bind(meals,S.Meals.Where(x=>!x.Pending && ids.Contains(x.FeederId)).OrderByDescending(x=>x.Time).Select(x=>new {x.Id,Время=x.Time,Кормушка=FeederName(x.FeederId),Кот=CatName(x.CatId),Источник=x.Source,Данные=S.Feeders.Single(f=>f.Id==x.FeederId).Measurement,План_г=x.Plan,Выдано_г=x.Given,Недодано_г=x.Plan-x.Given,Результат=x.Given>=x.Plan?"Выполнено":x.Given>0?"Частично":"Пропущено"}).ToList());
   Bind(notices,S.Notices.Where(x=>!x.Pending && (ids.Contains(x.FeederId)||S.Feeders.Any(f=>f.Id==x.FeederId && f.Guests.Contains(current.Id)))).OrderByDescending(x=>x.Time).Select(x=>new {x.Id,Время=x.Time,Кормушка=FeederName(x.FeederId),Причина=x.Text,Статус=x.Resolved?"Устранено":x.Closed?"Закрыто":x.Seen?"Просмотрено":"Новое"}).ToList());
   Bind(logs,S.Logs.Where(x=>!x.Pending && (current.Admin||x.OwnerId==current.Id)).OrderByDescending(x=>x.Time).Select(x=>new {Время=x.Time,Пользователь=x.Actor,Кормушка=FeederName(x.FeederId),Событие=EventText(x.Text)}).ToList());

   RefreshAnalytics();
  }
  void RefreshLists() {
   const string noMatch="Совпадений нет. Измени или очисти поисковый запрос.";
   feeders.Tag=feederFind!=null&&feederFind.Text.Trim().Length>0?noMatch:null;
   cats.Tag=catFind!=null&&catFind.Text.Trim().Length>0?noMatch:null;
   if(users!=null)users.Tag=userFind!=null&&userFind.Text.Trim().Length>0?noMatch:null;
   if(simulation!=null)Bind(simulation,S.Feeders.Where(f=>!f.Archived&&f.OwnerId==current.Id)
    .Select(f=>new {f.Id,Название=f.Name,Тип=f.Kind,Сценарий=f.Fault,Бак_г=f.Tank,Миска_г=Math.Round(f.Bowl,2),
     Заряд=f.Battery,Износ=f.Wear,Случайные_сбои=f.RandomFaults?"Да":"Нет"}).ToList());
   Bind(feeders,VisibleFeeders().Where(f=>Matches(feederFind,f.Name,OwnerName(f.OwnerId),CatName(f.CatId),f.Kind,f.Tags))
    .Select(f=>new {f.Id,Название=f.Name,Владелец=OwnerName(f.OwnerId),Кот=CatName(f.CatId),Тип=f.Kind,Доступ=current.Admin?"Администратор":f.OwnerId==current.Id?"Владелец":"Доверенный",
      Состояние=OverviewPanel.FeederStatus(f),Данные=f.Measurement,
      Бак_г=f.Offline?"—":f.Tank.ToString("0.##"),Миска_г=f.Offline?"—":f.Bowl.ToString("0.##"),
      Заряд=f.Offline?"—":f.Battery.ToString("0.##")+" %",Износ=f.Offline?"—":f.Wear.ToString("0.##")+" %",
      Прогноз=E.Forecast(f),Метки=f.Tags}).ToList());
   Bind(cats,S.Cats.Where(x=>!x.Archived && (current.Admin||x.OwnerId==current.Id)&&Matches(catFind,x.Name,OwnerName(x.OwnerId)))
    .Select(c=>new {c.Id,Имя=c.Name,Владелец=OwnerName(c.OwnerId),Норма_г=c.DailyNorm,План_на_день=E.Planned(c.Id,E.Now(c.OwnerId).Date),Выдано_сегодня=E.Issued(c.Id,E.Now(c.OwnerId).Date,true),Ритм=c.Rhythm}).ToList());
   if(current.Admin)Bind(users,S.Users.Where(x=>Matches(userFind,x.Login,x.Admin?"Администратор":"Владелец"))
    .OrderByDescending(x=>x.Admin).ThenBy(x=>x.Login).Select(x=>new {x.Id,Логин=x.Login,Роль=x.Admin?"Администратор":"Владелец",
      Кормушек=S.Feeders.Count(f=>!f.Archived&&f.OwnerId==x.Id),Котов=S.Cats.Count(c=>!c.Archived&&c.OwnerId==x.Id)}).ToList());
  }
  void Register() {using(var d=new Editor("Новый владелец")){var login=d.TextField("Логин","");var pass=d.TextField("Пароль","");pass.UseSystemPasswordChar=true;d.ValidateAction=delegate{E.Register(current,login.Text,pass.Text,false);};d.ShowDialog(this);}}
  void AddFeeder() {
   var owners=S.Users.Where(x=>!x.Admin).ToList();
   if(owners.Count==0)throw new ArgumentException("Сначала зарегистрируйте владельца.");
   using(var d=new Editor("Новая кормушка")) {
    var name=d.TextField("Название","");
    var owner=current.Admin?d.Choice("Владелец",Numbered(owners.Select(x=>x.Login)),null):null;
    var kind=d.Choice("Тип",new[]{"Без весов — дозатор фиксированных порций","С весами — винтовая подача"},null);
    d.ValidateAction=delegate {
     int ownerId=current.Admin?owners[owner.SelectedIndex].Id:current.Id;
     E.AddFeeder(current,ownerId,name.Text,kind.SelectedIndex==0?"Дозатор":"Весы и винт");
    };
    d.ShowDialog(this);
   }
  }
  void Transfer() {
   var f=SelectedFeeder();
   var owners=S.Users.Where(x=>!x.Admin && x.Id!=f.OwnerId).ToList();
   if(owners.Count==0)throw new ArgumentException("Нет другого владельца.");
   using(var d=new Editor("Передать устройство — "+f.Name)) {
    var target=d.Choice("Новый владелец. Расписания и доступ будут сняты. История останется у прежнего владельца.",Numbered(owners.Select(x=>x.Login)),null);
    d.ValidateAction=delegate{E.Transfer(current,f,owners[target.SelectedIndex]);};
    d.ShowDialog(this);
   }
  }
  void Share() {
   var f=SelectedFeeder();E.Own(current,f);
   using(var d=new Editor("Доступ к устройству — "+f.Name)) {
    var login=d.TextField("Логин другого владельца. Уже имеют доступ: "+(f.Guests.Count==0?"никто":string.Join(", ",Numbered(f.Guests.Select(OwnerName)))),"");
    var action=d.Choice("Просмотр устройства, уведомления и ручная выдача",new[]{"Предоставить доступ","Отозвать доступ"},null);
    d.ValidateAction=delegate{E.Share(current,f,login.Text,action.SelectedIndex==0);};d.ShowDialog(this);
   }
  }
  void Detach(bool archive) {
   var f=SelectedFeeder();E.Own(current,f);
   string message=archive?"Убрать устройство в архив без восстановления? Доступ других пользователей будет отозван.":"Отвязать кота?";
   if(MessageBox.Show(this,message+" Расписания будут сняты. История сохранится.",f.Name,MessageBoxButtons.YesNo)==DialogResult.Yes)E.Detach(current,f,archive);
  }
  void ArchiveCat() {
   var cat=S.Cats.Single(x=>x.Id==Selected(cats));
   if(MessageBox.Show(this,"Отправить профиль в архив без восстановления? История сохранится.",cat.Name,MessageBoxButtons.YesNo)==DialogResult.Yes)E.ArchiveCat(current,cat);
  }
  static readonly string[] Week={"Пн","Вт","Ср","Чт","Пт","Сб","Вс"};
  void ToggleSchedule() {
   var old=S.Schedules.Single(x=>x.Id==Selected(schedules));
   var copy=new Schedule{Id=old.Id,Name=old.Name,Start=old.Start,End=old.End,Slots=old.Slots,Feeders=old.Feeders,Days=old.Days,Paused=!old.Paused};
   E.SaveSchedule(current,copy,false);
  }
  void EditCat(bool edit) {
   var old=edit?S.Cats.Single(x=>x.Id==Selected(cats)):null;
   using(var d=new Editor(edit?"Профиль кота":"Новый кот")) {
    var name=d.TextField("Имя",old==null?"":old.Name);
    var norm=d.Number("Суточная норма, г",old==null?60:old.DailyNorm,1,2000);
    var rhythm=d.Choice("Ритм питания (день с 08:00 до 20:00)",
     new[]{"Равномерный","Дневной","Ночной"},old==null?null:old.Rhythm);
    d.ValidateAction=delegate {
     if(string.IsNullOrWhiteSpace(name.Text))throw new ArgumentException("Укажите имя.");
     if(current.Admin || old!=null&&old.OwnerId!=current.Id)throw new ArgumentException("Нет доступа.");
     if(old!=null && norm.Value<old.DailyNorm){
      decimal planned=E.Planned(old.Id,S.Clock.Date);
      if(planned>norm.Value && !E.ConfirmLimit("Сегодня запланировано "+planned+" г. Снизить норму до "+norm.Value+" г?"))throw new ArgumentException("Норма не изменена.");
     }
     if(old==null){old=new Cat{Id=S.Allocate(S.Cats,x=>x.Id),OwnerId=current.Id};S.Cats.Add(old);}
     old.Name=name.Text.Trim(); old.DailyNorm=norm.Value; old.Rhythm=rhythm.Text;
     E.Record(current,current.Id,0,"Сохранён профиль кота "+old.Name+", ритм питания — "+old.Rhythm);
    };
    d.ShowDialog(this);
   }
  }
  void EditFeeder() {
   var f=SelectedFeeder();E.Own(current,f);
   Engine.Connected(f);
   var ownCats=S.Cats.Where(x=>!x.Archived && x.OwnerId==current.Id).ToList();
   if(ownCats.Count==0) throw new ArgumentException("Сначала добавьте кота на вкладке «Коты».");
   using(var d=new Editor("Настройка кормушки")) {
    var name=d.TextField("Название",f.Name);
    var cat=d.Choice("Кот",Numbered(ownCats.Select(x=>x.Name)),null);
    cat.SelectedIndex=Math.Max(0,ownCats.FindIndex(x=>x.Id==f.CatId));
    var tags=d.TextField("Метки через точку с запятой",f.Tags);
    var cap=d.Number("Вместимость бака, г",f.Capacity,10,100000);
    var bowl=d.Number("Вместимость миски, г",f.BowlCapacity,1,Math.Max(100000,f.BowlCapacity));
    var dose=f.Kind=="Дозатор"?d.Number("Фиксированная доза, г",f.Dose,1,1000):null;
    var rate=f.Kind=="Дозатор"?null:d.Number("Скорость винтовой подачи, г/с",f.Rate,1,100);
    d.ValidateAction=delegate { E.ConfigureFeeder(current,f,name.Text,ownCats[cat.SelectedIndex].Id,tags.Text,cap.Value,dose==null?f.Dose:dose.Value,rate==null?f.Rate:rate.Value,bowl.Value); };
    d.ShowDialog(this);
   }
  }
  void ServiceFeeder() {
   var f=SelectedFeeder(); E.Own(current,f);
   using(var d=new Editor("Обслуживание — "+f.Name)) {
    d.Meter("Заряд",f.Battery,100,"%");
    d.Meter("Износ",f.Wear,100,"%");
    d.Meter("Бак",f.Tank,f.Capacity,"г");
    d.Meter("Миска",f.Bowl,f.BowlCapacity,"г");
    var action=d.Choice("Действие",new[]{"Без изменений","Зарядить","Обслужить механизм","Зарядить и обслужить"},null);
    var faults=d.Choice("Случайные сбои при выдаче",new[]{"Выключены","Включены"},f.RandomFaults?"Включены":"Выключены");
    var scenario=demo?d.Choice("Только для демо",new[]{"Обычная работа","Разрядить аккумулятор","Износить механизм до 100 %"},null):null;
    d.ValidateAction=delegate {
     int choice=action.SelectedIndex;
     if(scenario!=null && scenario.SelectedIndex!=0 && choice!=0)
      throw new ArgumentException("Для проверки сбоя оставьте действие «Без изменений».");
     E.Service(current,f,choice==1||choice==3,choice==2||choice==3);
     if(f.RandomFaults!=(faults.SelectedIndex==1)) {
      f.RandomFaults=faults.SelectedIndex==1;
      E.Record(current,f.OwnerId,f.Id,"Случайные сбои — "+faults.Text);
     }
     if(scenario!=null && scenario.SelectedIndex!=0) {
      if(scenario.SelectedIndex==1) f.Battery=0; else f.Wear=100;
      E.Record(current,f.OwnerId,f.Id,"Демо — "+scenario.Text);
     }
    };
    d.ShowDialog(this);
   }
  }
  void Refill() {var f=SelectedFeeder();using(var d=new Editor("Пополнение — "+f.Name)){var n=d.Number("Добавить корма, г. Свободно: "+(f.Capacity-f.Tank),Math.Min(500,f.Capacity-f.Tank),0,100000);d.ValidateAction=delegate{E.Refill(current,f,n.Value);};d.ShowDialog(this);}}
  void Feed() {var f=SelectedFeeder();Engine.Connected(f);using(var d=new Editor("Ручное кормление — "+f.Name)){bool doses=f.Kind=="Дозатор";
    var n=d.Number(doses?"Количество доз по "+f.Dose+" г (расчётная масса)":"Порция по весам, г",doses?1:Math.Min(20,f.Capacity),1,doses?Math.Floor(f.Capacity/f.Dose):f.Capacity);
    d.ValidateAction=delegate{E.Feed(current,f,doses?n.Value*f.Dose:n.Value);};d.ShowDialog(this);}}
  void SetFault() {var f=SelectedFeeder();using(var d=new Editor("Сценарий неисправности")){var fault=d.Choice("Неисправность (действует до ручного отключения)",f.Kind=="Дозатор"?new[]{"Нет","Потеря связи","Заклинивание"}:new[]{"Нет","Потеря связи","Ошибка датчика","Заклинивание"},f.Fault);var jam=d.Number("Заклинивание после выдачи, г",f.JamAfter,0,10000);jam.Enabled=fault.Text=="Заклинивание";fault.SelectedIndexChanged+=delegate{jam.Enabled=fault.Text=="Заклинивание";};d.ValidateAction=delegate{E.Own(current,f);f.JamAfter=jam.Value;E.Fault(current,f,fault.Text);};d.ShowDialog(this);}}
  void EditSchedule(bool edit) {
   Schedule old=edit?S.Schedules.Single(x=>x.Id==Selected(schedules)):null;if(old!=null&&old.OwnerId!=current.Id)throw new ArgumentException("Можно редактировать только свои расписания.");
   using(var d=new Editor("Расписание кормлений")) {
    var name=d.TextField("Название",old==null?"Ежедневное":old.Name);var start=d.Date("С даты",old==null?S.Clock.Date:old.Start);var end=d.Date("По дату включительно",old==null?S.Clock.Date.AddDays(1):old.End);
    var slots=d.Multi("По одному пункту на строку: ЧЧ:ММ порция_в_граммах",old==null?"08:00 20\r\n18:00 30":string.Join("\r\n",old.Slots.Select(x=>TimeSpan.FromMinutes(x.Minute).ToString(@"hh\:mm")+" "+x.Portion)));
    var days=d.Checks("Дни недели",Week,Week.Where((x,i)=>old==null||(old.Days&(1<<i))!=0));
    var list=VisibleFeeders().Where(f=>f.OwnerId==current.Id).ToList();var labels=Numbered(list.Select(x=>x.Name));
    var checks=d.Checks("Назначить кормушкам",labels,labels.Where((label,i)=>old!=null && old.Feeders.Contains(list[i].Id)));
    d.ValidateAction=delegate {var sc=new Schedule {Days=days.CheckedIndices.Cast<int>().Sum(i=>1<<i),Paused=old!=null&&old.Paused,Id=old==null?0:old.Id,Name=name.Text.Trim(),Start=start.Value.Date,End=end.Value.Date};foreach(string line in slots.Lines.Where(x=>!string.IsNullOrWhiteSpace(x))) {var parts=line.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);TimeSpan time;decimal portion;if(parts.Length!=2||!TimeSpan.TryParseExact(parts[0],@"hh\:mm",CultureInfo.InvariantCulture,out time)||!decimal.TryParse(parts[1],out portion))throw new ArgumentException("Пример строки: 08:00 20");sc.Slots.Add(new Slot{Minute=(int)time.TotalMinutes,Portion=portion});}foreach(int i in checks.CheckedIndices)sc.Feeders.Add(list[i].Id);E.SaveSchedule(current,sc,false);};d.ShowDialog(this);
   }
  }
  void DeleteSchedule() {var sc=S.Schedules.Single(x=>x.Id==Selected(schedules));if(sc.OwnerId!=current.Id||current.Admin)throw new ArgumentException("Нет доступа.");foreach(var f in S.Feeders.Where(x=>sc.Feeders.Contains(x.Id)))Engine.Connected(f);if(MessageBox.Show("Удалить расписание? История кормлений сохранится.","Удаление",MessageBoxButtons.YesNo)==DialogResult.Yes){S.Schedules.Remove(sc);E.Record(current,current.Id,0,"Удалено расписание "+sc.Name);}}
  void ExportSchedule() {var sc=S.Schedules.Single(x=>x.Id==Selected(schedules));if(!current.Admin&&sc.OwnerId!=current.Id)throw new ArgumentException("Нет доступа.");using(var d=new SaveFileDialog {Filter="JSON|*.json",FileName="schedule.json"})if(d.ShowDialog()==DialogResult.OK){var copy=new Schedule{Days=sc.Days,Paused=sc.Paused,Name=sc.Name,Start=sc.Start,End=sc.End,Slots=sc.Slots};File.WriteAllText(d.FileName,Storage.Json().Serialize(copy));E.Record(current,current.Id,0,"Экспортировано расписание "+sc.Name);}}
  void ImportSchedule() {using(var d=new OpenFileDialog {Filter="JSON|*.json"})if(d.ShowDialog()==DialogResult.OK){if(new FileInfo(d.FileName).Length>1000000)throw new ArgumentException("Файл слишком большой.");var sc=Storage.Json().Deserialize<Schedule>(File.ReadAllText(d.FileName));if(sc==null||sc.Slots==null||sc.Slots.Count>1000)throw new ArgumentException("Неверный файл расписания.");sc.Start=sc.Start.ToLocalTime();sc.End=sc.End.ToLocalTime();sc.Id=0;sc.Feeders=new List<int>();E.SaveSchedule(current,sc,true);MessageBox.Show(current.Admin?"Шаблон импортирован. Для передачи владельцу экспортируйте его в JSON.":"Выберите кормушки через «Редактировать / назначить».");}}
  void ShowAttempts() {var m=S.Meals.Single(x=>x.Id==Selected(meals));MessageBox.Show(string.Join("\r\n",S.Attempts.Where(x=>x.MealId==m.Id).Select((x,i)=>(i+1)+". "+x.Time.ToString("dd.MM HH:mm:ss")+": "+x.Given+" / "+x.Requested+" г — "+x.Result)),"Попытки кормления № "+(meals.CurrentRow.Index+1));}
  static string Csv(string s) {s=s??"";if(s.Length>0&&"=+-@".Contains(s[0]))s="'"+s;return "\""+s.Replace("\"","\"\"")+"\"";}
  void ExportLogs() {using(var d=new SaveFileDialog {Filter="CSV|*.csv",FileName="events.csv"})if(d.ShowDialog()==DialogResult.OK){var rows=new List<string>{"№;Время;Пользователь;Кормушка;Событие"};rows.AddRange(S.Logs.Where(x=>!x.Pending && (current.Admin||x.OwnerId==current.Id)).Select((x,i)=>string.Join(";",new[]{(i+1).ToString(),Csv(x.Time.ToString("yyyy-MM-dd HH:mm:ss")),Csv(x.Actor),Csv(FeederName(x.FeederId)),Csv(EventText(x.Text))})));File.WriteAllLines(d.FileName,rows,new System.Text.UTF8Encoding(true));E.Record(current,current.Id,0,"Экспортирован журнал событий");}}
  void RefreshAnalytics() {
   if(from==null||stats==null)return;
   var start=from.Value.Date;var finish=to.Value.Date.AddDays(1);
   string rangeError=null;
   if(finish<=start) rangeError="Дата окончания раньше даты начала.";
   else if(finish-start>TimeSpan.FromDays(366)) rangeError="Выберите период не длиннее 366 дней.";
   stats.Tag=rangeError;
   if(rangeError!=null) {
    stats.Rows.Clear();
    stats.Invalidate();
    chart.SetValues(new string[0],new decimal[0][],rangeError);
    return;
   }
   var ownCats=S.Cats.Where(x=>current.Admin||x.OwnerId==current.Id).ToList();var ids=new HashSet<int>(S.Feeders.Where(x=>current.Admin||x.OwnerId==current.Id).Select(x=>x.Id));
   Bind(stats,ownCats.Select(c=>new {c.Id,Кот=c.Name,Норма_г_в_день=c.DailyNorm,Источник=S.Feeders.Any(f=>f.Kind=="Дозатор"&&(f.CatId==c.Id||S.Meals.Any(m=>m.CatId==c.Id&&m.FeederId==f.Id)))?"Есть оценки":"Весы",План_г=S.Meals.Where(m=>!m.Pending&&m.CatId==c.Id&&m.Time>=start&&m.Time<finish).Sum(m=>m.Plan),Выдано_г=S.Attempts.Where(a=>a.Time>=start&&a.Time<finish&&S.Meals.Any(m=>!m.Pending&&m.Id==a.MealId&&m.CatId==c.Id)).Sum(a=>a.Given),Съедено_г=Math.Round(S.Eating.Where(e=>!e.Pending&&e.CatId==c.Id&&e.Time>=start&&e.Time<finish).Sum(e=>e.Grams),2),Неполных_кормлений=S.Meals.Count(m=>!m.Pending&&m.CatId==c.Id&&m.Time>=start&&m.Time<finish&&m.Given<m.Plan)}).ToList());
   var labels=new List<string>();var daily=new List<decimal[]>();
   var visibleMeals=S.Meals.Where(m=>!m.Pending&&ids.Contains(m.FeederId)).ToList();
   var mealIds=new HashSet<int>(visibleMeals.Select(m=>m.Id));
   var plan=visibleMeals.GroupBy(m=>m.Time.Date).ToDictionary(g=>g.Key,g=>g.Sum(m=>m.Plan));
   var given=S.Attempts.Where(a=>mealIds.Contains(a.MealId)).GroupBy(a=>a.Time.Date).ToDictionary(g=>g.Key,g=>g.Sum(a=>a.Given));
   var eaten=S.Eating.Where(e=>!e.Pending&&ids.Contains(e.FeederId)).GroupBy(e=>e.Time.Date).ToDictionary(g=>g.Key,g=>g.Sum(e=>e.Grams));
   for(var day=start;day<finish;day=day.AddDays(1)){
    decimal p,g,e;plan.TryGetValue(day,out p);given.TryGetValue(day,out g);eaten.TryGetValue(day,out e);
    labels.Add(day.ToString("dd.MM"));daily.Add(new[]{p,g,e});
   }
   chart.SetValues(labels.ToArray(),daily.ToArray(),"За выбранный период кормлений нет.");
  }
 }
}

