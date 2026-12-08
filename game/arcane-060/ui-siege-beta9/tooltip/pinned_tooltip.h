/* A separate native panel keeps the game hover tooltip available. */
static struct {
 U panel, label, parent, editor, editor_parent, world, owner, font, texture, request;
 float width, height, padding_x, padding_y;
 int wheel, middle_consumed;
 wchar_t full[RECRUIT_TEXT_CAP];
 SmoothScroll scroll;
} pinned;
static void refresh_summon_cards(const wchar_t*text);
static void hide_summon_preview(void);
static void track_summon_hover(void);

static int widget_bounds(U widget,float box[4]){
 if(!readable(widget,0x24)||!readable(P(widget,0x10),0x30))return 0;
 m1(0x2b6cf2,widget,(U)box);
 return box[2]>box[0]&&box[3]>box[1];
}

static int logical_cursor(HWND hwnd,POINT point,int screen,float* x,float* y){
 RECT client;
 U vp=P(base,0x5f94d0),wide,tall;
 if(screen&&!ScreenToClient(hwnd,&point))return 0;
 if(!GetClientRect(hwnd,&client)||client.right<=0||client.bottom<=0||!readable(vp,0x90))return 0;
 wide=P(vp,0x88);tall=P(vp,0x8c);
 if(!readable(wide,4)||!readable(tall,4))return 0;
 *x=(float)point.x*F(wide,0)/client.right;
 *y=(float)point.y*F(tall,0)/client.bottom;
 return 1;
}

static int inside_widget(HWND hwnd,LPARAM coords,int screen,U widget){
 POINT point={(short)LOWORD(coords),(short)HIWORD(coords)};
 float x,y,box[4];
 return widget_bounds(widget,box)&&logical_cursor(hwnd,point,screen,&x,&y)&&
        x>=box[0]&&x<box[2]&&y>=box[1]&&y<box[3];
}

static int pinned_panel(void){
 return readable(pinned.panel,0xc0)&&P(pinned.panel,0)==base+0x5024bc&&
        readable(P(pinned.panel,0x1c),34)&&equal((wchar_t*)P(pinned.panel,0x1c),L"PawPinnedTooltip");
}

static int pinned_visible(void){
 return pinned_panel()&&pinned.world&&in_game()&&P(base,0x5f3fb8)==pinned.world&&
        P(pinned.panel,8)==pinned.parent&&(P(pinned.panel,0x24)&1);
}

static void close_pinned(void){
 if(pinned.world)host->log("tooltip-style","PINNED_CLOSED");
 hide_summon_preview();
 if(pinned_panel()&&(P(pinned.panel,0x24)&1))m1(0x2b7271,pinned.panel,0);
 pinned.world=0;
 pinned.wheel=0;
 pinned.scroll.limit=0;
}

static int pin_source_allowed(U source){
 U manager=P(base,0x5f3fc0),name=0,editor;
 if(recruit_editor(source)||!manager)return 1;
 assign((U)&name,L"GameOrganizationEditor");
 if(!name)return 1;
 editor=m1(0xbdad3,manager,(U)&name);
 release(name);
 /* The open editor owns pinning. Saved companies and action buttons
    outside it must not replace the unit tooltip. */
 return !readable(editor,0x28)||P(editor,0)!=base+0x4a4f3c||
        !P(editor,8)||!(P(editor,0x24)&0x20);
}

static void pin_outside_click(HWND hwnd,LPARAM coords){
 if(pinned_visible()&&!inside_widget(hwnd,coords,0,pinned.panel))pinned.request=1;
}

static int pin_middle_click(HWND hwnd,LPARAM coords){
 U tip=live_tooltip,source;
 if(pinned_visible()&&inside_widget(hwnd,coords,0,pinned.panel)){
  pinned.middle_consumed=1;
  return 1;
 }
 if(readable(tip,0xc0)&&P(tip,0)==base+0x5024bc&&B(tip,0xbc)&&
    (source=P(tip,0x74))&&P(tip,0x8c)&&inside_widget(hwnd,coords,0,source)){
  pinned.request=tip;
  pinned.middle_consumed=1;
  return 1;
 }
 if(pinned_visible()){
  pinned.request=1;
  pinned.middle_consumed=1;
  return 1;
 }
 return 0;
}

static int pin_middle_release(void){
 if(!pinned.middle_consumed)return 0;
 pinned.middle_consumed=0;
 return 1;
}

static int pin_mouse_wheel(HWND hwnd,LPARAM coords,int delta){
 if(!pinned_visible())return 0;
 if(!inside_widget(hwnd,coords,1,pinned.panel)){
  float box[4]={0};
  widget_bounds(pinned.panel,box);
  host->log("tooltip-style","PINNED_WHEEL_OUTSIDE rect=%.1f,%.1f,%.1f,%.1f",
    (double)box[0],(double)box[1],(double)box[2],(double)box[3]);
  return 0;
 }
 if(pinned.scroll.limit>0)pinned.wheel-=delta;
 return 1;
}

static float measure_tooltip_text(const wchar_t*text,U font,float width){
 float size[2]={0};
 U raw=0;
 assign((U)&raw,text);
 if(!raw)return -1;
 ((Measure)(base+0x1b0f17))((U)&raw,(U)size,font,0,0,float_arg(width),0,0);
 release(raw);
 return size[1];
}

static void label_text(U label,const wchar_t*text){
 U raw=0;
 if(!readable(label,0x70)||!readable(P(label,0x6c),0xd0))return;
 assign((U)&raw,text);
 if(!raw)return;
 ((M1)P(P(label,0),0xc8))(label,0,(U)&raw);
 release(raw);
}
static void shift_tooltip_label(U label,const wchar_t*full,int offset){
 static wchar_t moved[RECRUIT_TEXT_CAP+48];
 float scale;
 size_t prefix;
 if(offset<=0){
  label_text(label,full);
  return;
 }
 scale=((F0)(base+0x2bd01e))(P(base,0x5f3fc0),0);
 if(!(scale>0&&scale<12))return;
 swprintf(moved,L"<SetY=-%.2f>",(double)offset*scale);
 prefix=wcslen(moved);
 wcscpy(moved+prefix,full);
 label_text(label,moved);
}

static void show_pinned_scroll(void){
 U portrait=portrait_for(pinned.panel);
 shift_tooltip_label(pinned.label,pinned.full,pinned.scroll.displayed);
 if(portrait){
  if(pinned.texture&&pinned.scroll.displayed<=1)m2(0x2b8d4b,portrait,pinned.texture,0);
  m1(0x2b7271,portrait,pinned.texture&&pinned.scroll.displayed<=1);
 }
 refresh_summon_cards(pinned.full);
}

static U create_panel(const wchar_t*resource,U parent){
 U path=0,panel=((U(__cdecl*)(U))(base+0x2ef03c))(0xc0);
 if(!panel)return 0;
 assign((U)&path,resource);
 panel=m2(0x2a9fe6,panel,(U)&path,1);
 release(path);
 if(!panel)return 0;
 ((M0)P(P(panel,0),0xc8))(panel,0);
 if(!m2(0x2b7486,parent,panel,0))return 0;
 ((M1)P(P(panel,0),0x1c))(panel,0,0);
 return panel;
}

static void set_box(U widget,float x,float y,float width,float height){
 m2(0x2b701c,widget,float_arg(x),float_arg(y));
 m2(0x2b70ee,widget,float_arg(width),float_arg(height));
}

static int open_pinned(U tip){
 U parent=P(tip,8),original=P(tip,0x88),view,font,manager=P(base,0x5f3fc0),original_view;
 U vp=P(base,0x5f94d0),wide,tall,clip,flags;
 float screen_w,screen_h,box[4],parent_box[4]={0},x,y,w,h,body_h;
 const wchar_t*text=(wchar_t*)P(tip,0x8c);
 if(!parent||!original||!text||!*text||!readable(vp,0x90)||!widget_bounds(tip,box)){
  host->log("tooltip-style","PIN_HANDLE_FAILED source=%08x parent=%08x label=%08x",tip,parent,original);
  return 0;
 }
 wide=P(vp,0x88);tall=P(vp,0x8c);
 if(!readable(wide,4)||!readable(tall,4))return 0;
 screen_w=F(wide,0);screen_h=F(tall,0);
 if(!(screen_w>320&&screen_h>240))return 0;
 if(!pinned_panel()){
  pinned.panel=create_panel(L"UI/Game/tooltip.tgi:PawPinnedTooltip",parent);
  if(!pinned.panel){host->log("tooltip-style","PIN_CONSTRUCTOR_FAILED parent=%08x",parent);return 0;}
 }else if(P(pinned.panel,8)!=parent){
  U current=P(pinned.panel,8);
  if(current&&!m2(0x2b74f9,current,pinned.panel,1))return 0;
  if(!m2(0x2b7486,parent,pinned.panel,0))return 0;
 }
 pinned.parent=parent;
 pinned.label=P(pinned.panel,0x88);
 if(!readable(pinned.label,0x70)){host->log("tooltip-style","PIN_LABEL_FAILED panel=%08x",pinned.panel);return 0;}
 view=P(pinned.label,0x6c);
 if(!readable(view,0xd0)){
  host->log("tooltip-style","PIN_LABEL_VIEW_FAILED panel=%08x label=%08x",pinned.panel,pinned.label);
  return 0;
 }
 original_view=P(original,0x6c);
 font=readable(original_view,0xd0)?P(original_view,0xcc):0;
 if(!readable(font,0x2c4)){
  host->log("tooltip-style","PIN_LABEL_FONT_FAILED panel=%08x label=%08x view=%08x font=%08x",
    pinned.panel,pinned.label,view,font);
  return 0;
 }
 clip=readable(view,0xb4)?P(view,0xb0):0;
 flags=readable(clip,4)?P(clip,0):0;
 if(readable(flags,0x99))B(flags,0x98)=1;
 pinned.editor=recruit_editor(P(tip,0x74));
 pinned.editor_parent=pinned.editor?P(pinned.editor,8):0;
 pinned.owner=manager?P(manager,0x8c):0;
 pinned.font=font;
 pinned.padding_x=F(pinned.panel,0xb4);
 pinned.padding_y=F(pinned.panel,0xb8);
 if(!(pinned.padding_x>=0&&pinned.padding_x<50&&pinned.padding_y>=0&&pinned.padding_y<50))return 0;
 /* Keep the same visible rectangle. Additional summon-card rows and long
    descriptions extend the scrollable content inside that rectangle. */
 x=tooltip_clamp(box[0],0,screen_w);
 y=tooltip_clamp(box[1],0,screen_h);
 w=tooltip_clamp(box[2],0,screen_w)-x;
 h=tooltip_clamp(box[3],0,screen_h)-y;
 pinned.width=w-2*pinned.padding_x;
 pinned.height=h-2*pinned.padding_y;
 if(pinned.width<=0||pinned.height<=0)return 0;
 wcsncpy(pinned.full,text,RECRUIT_TEXT_CAP-1);
 pinned.full[RECRUIT_TEXT_CAP-1]=0;
 body_h=measure_tooltip_text(pinned.full,pinned.font,pinned.width);
 if(!(body_h>0)){host->log("tooltip-style","PIN_TEXT_MEASURE_FAILED");return 0;}
 pinned.wheel=0;
 scroll_bounds(&pinned.scroll,body_h+.5f,pinned.height);
 widget_bounds(parent,parent_box);
 set_box(pinned.panel,x-parent_box[0],y-parent_box[1],w,h);
 set_box(pinned.label,pinned.padding_x,pinned.padding_y,pinned.width,pinned.height);
 pinned.texture=portrait_texture(tip,0,0);
 pinned.world=P(base,0x5f3fb8);
 show_pinned_scroll();
 m1(0x2b7271,pinned.panel,1);
 host->log("tooltip-style","PINNED_TOOLTIP recruit=%u scrollLimit=%.2f box=%.1f,%.1f,%.1f,%.1f source=%.1f,%.1f,%.1f,%.1f",
   !!pinned.editor,(double)pinned.scroll.limit,(double)x,(double)y,(double)(x+w),(double)(y+h),
   (double)box[0],(double)box[1],(double)box[2],(double)box[3]);
 return 1;
}

static void pin_tick(void){
 U request=pinned.request,manager=P(base,0x5f3fc0);
 pinned.request=0;
 if(pinned.world&&(!pinned_visible()||
    (pinned.editor&&(!readable(pinned.editor,0x28)||P(pinned.editor,0)!=base+0x4a4f3c||
      !pinned.editor_parent||P(pinned.editor,8)!=pinned.editor_parent||
      !(P(pinned.editor,0x24)&0x20)))||!manager||P(manager,0x8c)!=pinned.owner))close_pinned();
 if(request==1)close_pinned();
 else if(request&&in_game()&&readable(request,0xc0)&&P(request,0)==base+0x5024bc&&
         pin_source_allowed(P(request,0x74))){
  close_pinned();
  open_pinned(request);
 }
 if(!pinned_visible())return;
 track_summon_hover();
 if(pinned.scroll.limit<=0)return;
 if(pinned.wheel){
  scroll_wheel(&pinned.scroll,-pinned.wheel,48);
  pinned.wheel=0;
  host->log("tooltip-style","PINNED_SCROLL target=%.2f",(double)pinned.scroll.target);
 }
 if(scroll_frame(&pinned.scroll,GetTickCount()))show_pinned_scroll();
}
