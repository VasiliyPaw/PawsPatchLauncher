#define SUMMON_WIDGETS 24
#define SUMMON_MARKER_LENGTH 11

typedef struct {
 U panel,card[SUMMON_WIDGETS],unit[SUMMON_WIDGETS],count;
} SummonCards;

static SummonCards hover_cards,pinned_cards;
static U pending_hover_summon_panel;
static struct {
 U world,font;
 float width,height;
 wchar_t text[RECRUIT_TEXT_CAP];
} hover_layout;

static struct {
 U panel,selected;
 DWORD since;
} summoned_view;

static void expand_summon_markers(wchar_t*target,const wchar_t*text){
 wchar_t*end=target+RECRUIT_TEXT_CAP-1;
 while(*text&&target<end){
  if(starts(text,SUMMON_MARKER)){
   const wchar_t*close=wcschr(text,L'>');
   if(close&&close-text<24&&end-target>32){
    size_t n=(size_t)(close-text+1);
    if(target==end-(RECRUIT_TEXT_CAP-1)||target[-1]!=L'\n')*target++=L'\n';
    wmemcpy(target,text,n);target+=n;
    wmemcpy(target,L" \n \n \n",6);target+=6;
    text=close+1;
    continue;
   }
  }
  *target++=*text++;
 }
 *target=0;
}

static void hide_summon_preview(void){
 U panel=summoned_view.panel;
 if(readable(panel,0xc0)&&P(panel,0)==base+0x5024bc&&
    readable(P(panel,0x1c),34)&&equal((wchar_t*)P(panel,0x1c),L"PawSummonPreview"))
  m1(0x2b7271,panel,0);
 summoned_view.selected=0;
}

static U summon_definition(const wchar_t*name){
 U registry=P(base,0x5f3fb4),key=0,def;
 if(!registry||!P(registry,0xc))return 0;
 assign((U)&key,name);
 if(!key)return 0;
 def=m1(0x2edb9,P(registry,0xc),key);
 release(key);
 return readable(def,0x178)?def:0;
}

static void create_summon_widgets(U panel,int locked){
 SummonCards*cards=locked?&pinned_cards:&hover_cards;
 wchar_t name[40];
 U i,key=0,widget;
 if(cards->panel==panel&&readable(cards->card[0],0x28)&&P(cards->card[0],8)==panel)return;
 memset(cards,0,sizeof(*cards));
 cards->panel=panel;
 if(!locked)hover_layout.world=0;
 for(i=0;i<SUMMON_WIDGETS;i++){
  swprintf(name,L"PawSummonCard%u",i);
  assign((U)&key,name);
  widget=((C2)(base+0x9a864))((U)&key,0);
  release(key);key=0;
  if(widget&&m2(0x2b7486,panel,widget,0)){
   cards->card[i]=widget;
   m1(0x2b7271,widget,0);
  }
 }
}

static void render_summon_cards(SummonCards*cards,const wchar_t*text,int offset){
 U panel=cards->panel,label,view,font,i,n=0;
 float box[4],px,py,width,height;
 const wchar_t*mark=text?wcsstr(text,SUMMON_MARKER):0;
 static wchar_t prefix[RECRUIT_TEXT_CAP+160];
 if(!widget_bounds(panel,box))return;
 label=P(panel,0x88);
 view=readable(label,0x70)?P(label,0x6c):0;
 font=readable(view,0xd0)?P(view,0xcc):0;
 px=F(panel,0xb4);py=F(panel,0xb8);
 width=box[2]-box[0]-2*px;height=box[3]-box[1]-2*py;
 if(cards==&hover_cards){
  if(!mark||!readable(font,0x2c4)){
   hover_layout.world=0;
   if(!cards->count)return;
  }else{
   U world=P(base,0x5f3fb8);
   if(hover_layout.world==world&&hover_layout.font==font&&hover_layout.width==width&&
      hover_layout.height==height&&equal(hover_layout.text,text))return;
   hover_layout.world=world;hover_layout.font=font;
   hover_layout.width=width;hover_layout.height=height;
   wcsncpy(hover_layout.text,text,RECRUIT_TEXT_CAP-1);
   hover_layout.text[RECRUIT_TEXT_CAP-1]=0;
  }
 }
 while(mark&&readable(font,0x2c4)&&n<SUMMON_WIDGETS){
  wchar_t*end;
  unsigned long row=wcstoul(mark+SUMMON_MARKER_LENGTH,&end,10);
  float x=px,y;
  size_t len=(size_t)(mark-text);
  if(*end!=L'>'||row>=sizeof(summon_rows)/sizeof(*summon_rows)||len>=RECRUIT_TEXT_CAP)break;
  wmemcpy(prefix,text,len);prefix[len]=0;
  y=py+measure_tooltip_text(prefix,font,width)-offset;
  for(i=0;summon_rows[row].actors[i]&&n<SUMMON_WIDGETS;i++){
   U def=summon_definition(summon_rows[row].actors[i]),widget;
   if(!def||!P(def,0xf0)||x+30>px+width||y<py||y+30>py+height)continue;
   widget=cards->card[n];
   if(!widget)break;
   set_box(widget,x,y,30,30);
   m2(0x2b8d4b,widget,P(def,0xf0),0);
   m1(0x2b7271,widget,1);
   cards->unit[n++]=def;
   x+=36;
  }
  mark=wcsstr(end+1,SUMMON_MARKER);
 }
 for(i=n;i<cards->count;i++){
  if(cards->card[i])m1(0x2b7271,cards->card[i],0);
  cards->unit[i]=0;
 }
 cards->count=n;
 if(n){
  if(widget_bounds(cards->card[0],box))
   host->log("tooltip-style",cards==&pinned_cards?
     "SUMMON_CARDS_SHOWN %u first=%.1f,%.1f,%.1f,%.1f":
     "SUMMON_CARDS_HOVER %u first=%.1f,%.1f,%.1f,%.1f",n,
     (double)box[0],(double)box[1],(double)box[2],(double)box[3]);
 }
}

static void refresh_summon_cards(const wchar_t*text){
 hide_summon_preview();
 if(pinned_cards.panel==pinned.panel)render_summon_cards(&pinned_cards,text,pinned.scroll.displayed);
}

static void queue_hover_summon_cards(U panel){
 if(panel==hover_cards.panel)pending_hover_summon_panel=panel;
}

static void update_hover_summon_cards(void){
 U panel=pending_hover_summon_panel;
 if(!panel||!in_game())return;
 if(hover_cards.panel!=panel||!readable(panel,0xc0)||P(panel,0)!=base+0x5024bc){
  pending_hover_summon_panel=0;
  return;
 }
 if(!(P(panel,0x24)&1))return;
 pending_hover_summon_panel=0;
 render_summon_cards(&hover_cards,(wchar_t*)P(panel,0x8c),0);
}

static void show_summon_preview(U def){
 U panel=summoned_view.panel,label,portrait,raw=0,empty1[2]={0},empty2[2]={0};
 U parent=pinned.parent,vp=P(base,0x5f94d0),tall,view,flags,clip;
 float pin_box[4],parent_box[4]={0},size[2],screen_h,available,w,h,x,y,px,py;
 typedef U(__cdecl*C6)(U,U,U,U,U,U);
 if(!widget_bounds(pinned.panel,pin_box)||!readable(vp,0x90))return;
 tall=P(vp,0x8c);
 if(!readable(tall,4))return;
 screen_h=F(tall,0);
 available=pin_box[0]-6;
 if(available<180)return;
 if(!readable(panel,0xc0)||P(panel,0)!=base+0x5024bc||!readable(P(panel,0x1c),34)||
    !equal((wchar_t*)P(panel,0x1c),L"PawSummonPreview")){
  panel=create_panel(L"UI/Game/tooltip.tgi:PawSummonPreview",parent);
  if(!panel)return;
  summoned_view.panel=panel;
 }else if(P(panel,8)!=parent){
  if(P(panel,8)&&!m2(0x2b74f9,P(panel,8),panel,1))return;
  if(!m2(0x2b7486,parent,panel,0))return;
 }
 label=P(panel,0x88);
 if(!readable(label,0x70)||!readable(P(label,0x6c),0xd0)||!font_ready(L"small"))return;
 view=P(label,0x6c);clip=P(view,0xb0);
 flags=readable(clip,4)?P(clip,0):0;
 if(readable(flags,0x99))B(flags,0x98)=1;
 summon_preview_building=1;
 ((C6)(base+0x117269))((U)&raw,def,0,0,(U)empty1,(U)empty2);
 summon_preview_building=0;
 if(!raw)return;
 assign(panel+0x8c,(wchar_t*)raw);
 release(raw);
 format(panel,def);
 px=F(panel,0xb4);py=F(panel,0xb8);
 w=tooltip_clamp(320,180,available);
 measured(panel,w,size);
 if(size[1]+2*py>screen_h-12){
  w=tooltip_clamp(480,180,available);
  measured(panel,w,size);
 }
 if(!(size[1]>0))return;
 h=tooltip_clamp(size[1]+2*py+1,60,screen_h-12);
 x=pin_box[0]-w;
 y=tooltip_clamp(pin_box[3]-h,6,screen_h-h-6);
 widget_bounds(parent,parent_box);
 set_box(panel,x-parent_box[0],y-parent_box[1],w,h);
 set_box(label,px,py,w-2*px,h-2*py);
 label_text(label,(wchar_t*)P(panel,0x8c));
 portrait=portrait_for(panel);
 if(portrait&&P(def,0xf0))m1(0x2b7271,portrait,1);
 m1(0x2b7271,panel,1);
 host->log("tooltip-style","SUMMON_CARD_HOVER %ls box=%.1f,%.1f,%.1f,%.1f",
   (wchar_t*)P(def,8),(double)x,(double)y,(double)(x+w),(double)(y+h));
}

static void track_summon_hover(void){
 POINT pt;
 float x,y,box[4];
 U i;
 if(!wheel_window||GetForegroundWindow()!=wheel_window||!GetCursorPos(&pt)||
    !logical_cursor(wheel_window,pt,1,&x,&y)){hide_summon_preview();return;}
 for(i=0;i<SUMMON_WIDGETS&&pinned_cards.unit[i];i++){
  U card=pinned_cards.card[i];
  if(widget_bounds(card,box)&&x>=box[0]&&x<box[2]&&y>=box[1]&&y<box[3])break;
 }
 if(i==SUMMON_WIDGETS||!pinned_cards.unit[i]){
  if(summoned_view.selected)hide_summon_preview();
  return;
 }
 if(summoned_view.selected!=i+1){
  hide_summon_preview();
  summoned_view.selected=i+1;
  summoned_view.since=GetTickCount();
 }else if(summoned_view.since&&(DWORD)(GetTickCount()-summoned_view.since)>=250){
  summoned_view.since=0;
  show_summon_preview(pinned_cards.unit[i]);
 }
}
