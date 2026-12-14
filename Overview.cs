using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace CatFeeder {
 internal sealed class OverviewPanel : TableLayoutPanel {
  static readonly Color Soft=Color.FromArgb(245,249,249), Gold=Color.FromArgb(255,244,218),
   GoldInk=Color.FromArgb(117,71,7), Red=Color.FromArgb(139,44,55), RedSoft=Color.FromArgb(252,233,234);
  Label[] metric=new Label[3], metricDetail=new Label[3];
  readonly Label description, next, nextDetail;
  readonly bool admin;
  readonly List<FeederCard> cards=new List<FeederCard>();

  internal OverviewPanel(bool isAdmin,bool demo,Action<Feeder> openFeeder,Action primary,Action secondary) {
   admin=isAdmin; Dock=DockStyle.Fill; Margin=Padding.Empty; Padding=new Padding(8,3,8,7);
   BackColor=Theme.White; ColumnCount=1;RowCount=4;
   ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   RowStyles.Add(new RowStyle(SizeType.Absolute,88));
   RowStyles.Add(new RowStyle(SizeType.Absolute,113));
   RowStyles.Add(new RowStyle(SizeType.Absolute,45));
   RowStyles.Add(new RowStyle(SizeType.Percent,100));
   var hero=Box(2);hero.Padding=new Padding(14,8,12,8);hero.BackColor=Theme.Dark;
   hero.RowStyles.Add(new RowStyle(SizeType.Percent,60));hero.RowStyles.Add(new RowStyle(SizeType.Percent,40));
   var title=MakeLabel(admin?"Панель администратора":"Статус кормления",20,Theme.White,true);
   description=MakeLabel(demo?"ДЕМОРЕЖИМ   /   Изменения не попадают в рабочие данные.":admin?
    "Пользователи, устройства и состояние системы в одном месте.":"Твои коты, запасы корма и ближайшая выдача.",10,Color.FromArgb(204,232,231),false);
   hero.Controls.Add(title,0,0);hero.Controls.Add(description,0,1);Controls.Add(hero,0,0);

   var metrics=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0,9,0,4)};
   for(int i=0;i<3;i++) {
    metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
    var tile=Box(3);tile.BackColor=i==0?Theme.Selected:Soft;tile.Padding=new Padding(12,5,8,4);
    tile.Margin=new Padding(0,0,i==2?0:8,0);
    tile.RowStyles.Add(new RowStyle(SizeType.Absolute,24));tile.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
    tile.RowStyles.Add(new RowStyle(SizeType.Absolute,24));
    tile.Controls.Add(MakeLabel(i==0?"Кормушки":i==1?"Коты":admin?"Пользователи":"Выдано сегодня",10,Theme.Muted,true),0,0);
    metric[i]=MakeLabel("—",20,Theme.Ink,true);
    metricDetail[i]=MakeLabel("",9,Theme.Muted,false);
    tile.Controls.Add(metric[i],0,1);tile.Controls.Add(metricDetail[i],0,2);metrics.Controls.Add(tile,i,0);
   }
   Controls.Add(metrics,0,1);

   var bar=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty,Padding=new Padding(0,3,0,0)};
   var primaryBtn=Theme.ActionButton(admin?"Зарегистрировать владельца":"Открыть кормушки",true);
   primaryBtn.Click+=delegate {primary();};bar.Controls.Add(primaryBtn);
   var secondaryBtn=Theme.ActionButton(admin?"Добавить кормушку":"Открыть расписания",false);
   secondaryBtn.Click+=delegate {secondary();};bar.Controls.Add(secondaryBtn);Controls.Add(bar,0,2);

   var bottom=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
   bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,64));bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,36));
   var devices=Box(4);devices.BackColor=Soft;devices.Padding=new Padding(10,3,10,5);devices.Margin=new Padding(0,0,8,0);
   devices.RowStyles.Add(new RowStyle(SizeType.Absolute,27));
   for(int i=0;i<3;i++)devices.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));
   devices.Controls.Add(MakeLabel("Состояние кормушек",11,Theme.Ink,true),0,0);
   for(int i=0;i<3;i++){var card=new FeederCard(openFeeder);cards.Add(card);devices.Controls.Add(card.Layout,0,i+1);}
   bottom.Controls.Add(devices,0,0);
   var plan=Box(3);plan.BackColor=Gold;plan.Padding=new Padding(13,5,12,6);
   plan.RowStyles.Add(new RowStyle(SizeType.Absolute,23));plan.RowStyles.Add(new RowStyle(SizeType.Absolute,35));
   plan.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   plan.Controls.Add(MakeLabel(admin?"Внимание":"Следующее кормление",11,GoldInk,true),0,0);
   next=MakeLabel("—",16,Theme.Ink,true);plan.Controls.Add(next,0,1);
   nextDetail=MakeLabel("",10,Theme.Muted,false);nextDetail.TextAlign=ContentAlignment.TopLeft;plan.Controls.Add(nextDetail,0,2);
   bottom.Controls.Add(plan,1,0);Controls.Add(bottom,0,3);
  }

  static TableLayoutPanel Box(int rows) {
   var box=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=rows,Margin=Padding.Empty};
   box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   return box;
  }
  static Label MakeLabel(string text,float size,Color color,bool bold) {
   return new Label {Text=text,Dock=DockStyle.Fill,AutoEllipsis=true,Margin=Padding.Empty,ForeColor=color,
    Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft};
  }
  static bool NeedsAttention(Feeder f) {return FeederStatus(f)!="Готова";}
  static bool Stopped(Feeder f) {return f.Fault!="Нет"||f.Battery<=0||f.Wear>=100;}
  internal static string FeederStatus(Feeder f) {
   if(f.Offline)return "Нет связи";
   if(f.Battery<=0)return "Нет заряда";
   if(f.Wear>=100)return "Нужен ремонт";
   if(f.Fault!="Нет")return f.Fault;
   decimal minimum=f.Kind=="Дозатор"?f.Dose:0;
   if(f.Bowl>=f.BowlCapacity || f.BowlCapacity-f.Bowl<minimum)return "Миска полна";
   if(f.Battery<=15 || f.Battery*20<minimum)return "Мало заряда";
   if(f.Wear>=90 || (100-f.Wear)*100<minimum)return "Высокий износ";
   if(f.Tank<=0)return "Бак пуст";
   if(f.Tank<minimum || f.Tank<=f.Capacity/5)return "Мало корма";
   return f.CatId==0?"Кот не назначен":"Готова";
  }
  internal sealed class Upcoming {
   internal DateTime Time;internal Feeder Feeder;internal decimal Grams;
  }
  internal static Upcoming NextFeeding(State state,User member,IEnumerable<Feeder> visible) {
   if(member.Admin)return null;
   var allowed=visible.ToDictionary(f=>f.Id);
   Upcoming best=null;
   foreach(var plan in state.Schedules.Where(s=>s.OwnerId==member.Id)) {
    var first=plan.Start.Date>state.Clock.Date?plan.Start.Date:state.Clock.Date;
    foreach(int feederId in plan.Feeders.Distinct().OrderBy(id=>id)) {
     Feeder f;if(!allowed.TryGetValue(feederId,out f))continue;
     foreach(var slot in plan.Slots.Where(x=>x.Minute>=0&&x.Minute<1440)) {
      var time=first.AddMinutes(slot.Minute);
      if(time<=state.Clock)time=time.AddDays(1);
      int skip=0;while(skip<7 && !plan.Runs(time)){time=time.AddDays(1);skip++;}
      if(skip<7 && time.Date<=plan.End.Date&&(best==null||time<best.Time))
       best=new Upcoming {Time=time,Feeder=f,Grams=slot.Portion};
     }
    }
   }
   return best;
  }
  internal void UpdateState(State state,User member,List<Feeder> visible,int catCount) {
   var ids=new HashSet<int>(visible.Select(f=>f.Id));
   int alerts=visible.Count(NeedsAttention);
   metric[0].Text=visible.Count.ToString();metricDetail[0].Text=alerts==0?"Нет проблем с устройствами":"Требуют внимания: "+alerts;
   metric[1].Text=catCount.ToString();metricDetail[1].Text=admin?"Профили всех владельцев":"Твои профили";
   if(admin){metric[2].Text=state.Users.Count.ToString();metricDetail[2].Text="Владельцев: "+state.Users.Count(u=>!u.Admin);}
   else {
    var today=state.Clock.Date;
    var meals=new HashSet<int>(state.Meals.Where(m=>!m.Pending&&ids.Contains(m.FeederId)).Select(m=>m.Id));
    metric[2].Text=state.Attempts.Where(a=>a.Time.Date==today&&meals.Contains(a.MealId)).Sum(a=>a.Given).ToString("0.##")+" г";
    metricDetail[2].Text="За текущие модельные сутки";
   }
   var ordered=visible.OrderByDescending(NeedsAttention).ThenBy(f=>f.Name,StringComparer.CurrentCultureIgnoreCase).Take(3).ToArray();
   for(int i=0;i<cards.Count;i++)cards[i].Set(i<ordered.Length?ordered[i]:null,i+1);
   if(ordered.Length==0)cards[0].SetEmpty(admin?"Зарегистрируй владельца и добавь первую кормушку.":"Открой «Кормушки» и добавь первую кормушку.");
   if(admin) {
    var unseen=state.Notices.Count(n=>!n.Pending&&!n.Closed&&!n.Resolved&&ids.Contains(n.FeederId));
    next.Text=alerts==0?"Всё спокойно":alerts+" к проверке";
    nextDetail.Text=alerts==0?"Нет кормушек с пустым баком, низким запасом или неисправностью.":unseen>0?
     "Необработанных уведомлений: "+unseen+". Проверь вкладки «Кормушки» и «Уведомления».":
     "Проверь состояние устройств и привязку к профилям котов.";
   } else {
    var upcoming=NextFeeding(state,member,visible);
    next.Text=upcoming==null?"Пока нет":upcoming.Time.ToString(upcoming.Time.Date==state.Clock.Date?"HH:mm":"dd.MM  HH:mm");
    nextDetail.Text=upcoming==null?"Создай расписание и назначь его кормушке.":upcoming.Feeder.Name+"  ·  "+upcoming.Grams.ToString("0.##")+" г по расписанию."+
     (NeedsAttention(upcoming.Feeder)?" Проверь кормушку.":"");
   }
  }

  sealed class FeederCard {
   internal TableLayoutPanel Layout;
   readonly Label name, status;
   readonly Button link;
   Feeder current;
   internal FeederCard(Action<Feeder> onOpen) {
    Layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0,2,0,1),Padding=new Padding(5,0,0,0),BackColor=Theme.White};
    Layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,46));Layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,54));
    Layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,79));
    name=MakeLabel("",10,Theme.Ink,true);status=MakeLabel("",9,Theme.Muted,false);status.Padding=new Padding(6,0,1,0);
    link=Theme.ActionButton("Открыть",false);link.MinimumSize=new Size(70,26);link.Margin=new Padding(2);link.Padding=Padding.Empty;link.Anchor=AnchorStyles.Right;
    link.Click+=delegate {if(current!=null)onOpen(current);};
    Layout.Controls.Add(name,0,0);Layout.Controls.Add(status,1,0);Layout.Controls.Add(link,2,0);
   }
   internal void SetEmpty(string text) {
    name.Text=text;name.ForeColor=Theme.Muted;
    Layout.SetColumnSpan(name,3);name.Visible=true;
   }
   internal void Set(Feeder f,int number) {
    Layout.SetColumnSpan(name,1);name.ForeColor=Theme.Ink;
    current=f;name.Visible=status.Visible=link.Visible=f!=null;
    Layout.BackColor=f==null?Soft:Theme.White;
    if(f==null)return;
    name.Text=number+": "+f.Name;
    status.Text=f.Offline?"Нет связи":FeederStatus(f)+"  ·  "+f.Tank.ToString("0.##")+" г";
    status.ForeColor=NeedsAttention(f)?(Stopped(f)?Red:GoldInk):Theme.Accent;
    status.BackColor=Stopped(f)?RedSoft:Theme.White;
   }
  }
 }
}
