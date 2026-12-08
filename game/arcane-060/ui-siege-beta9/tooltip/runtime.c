/* Native presentation only. All native visibility/ownership/requirement checks
 * run before styling; existing costs, upkeep and combat values are retained. */
#include <windows.h>
#include <stdint.h>
#include <stdlib.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>
#include <math.h>
#include "tooltip_text.h"
#include "font_readiness.h"
#include "recruit_tooltip_layout.h"
#include "smooth_scroll.h"
#include "recruit_page_bounds.h"
#define RECRUIT_TEXT_CAP 65536
#include "summon_cards.h"
#define U unsigned
#define FC __attribute__((fastcall))
#define P(a,o) (*(U*)((U)(a)+(o)))
#define F(a,o) (*(float*)((U)(a)+(o)))
#define B(a,o) (*(unsigned char*)((U)(a)+(o)))
#include "hints.h"
typedef struct{U api;uintptr_t exeBase;const wchar_t*gameDir,*modsDir;void(__cdecl*log)(const char*,const char*,...);}Host;
typedef U(FC*M0)(U,U);typedef U(FC*M1)(U,U,U);typedef U(FC*M2)(U,U,U,U);typedef U(FC*M3)(U,U,U,U,U);
typedef float(FC*F0)(U,U);typedef float(FC*F1)(U,U,U);
typedef U(__cdecl*C2)(U,U);typedef U(__cdecl*Measure)(U,U,U,U,U,U,U,U);
typedef struct{U at,n;unsigned char before[16];void*trampoline;}Hook;
static const Host*host;static U base,thread,busy,current_def,depth,portrait_count,style_count;
static Hook hooks[8];
static struct{U tip,portrait,texture;}portraits[8];
static struct{wchar_t title[160];U def,texture,ambiguous;}titles[2048];static U title_count,actor_registry_seen;
static wchar_t name_cache[NAME_HINT_COUNT][160];static U text_manager_seen;
static const wchar_t*description_cache[NAME_HINT_COUNT];
static wchar_t context_names[CONTEXT_HINT_COUNT][160];
static const wchar_t*context_descriptions[CONTEXT_HINT_COUNT];
static U context_manager_seen,context_count;
static U last_title_builder,last_title_actor;
static int summon_preview_building;
#define SUMMON_MARKER L"<PawSummon="
static void create_summon_widgets(U panel,int locked);
static void expand_summon_markers(wchar_t*target,const wchar_t*text);
static wchar_t output[65536],copy[65536],plain[1024],temporary[4096];
static HWND wheel_window;
static WNDPROC previous_wndproc;
static U live_tooltip;
static const UINT_PTR tooltip_timer=0x50415731;
static void tooltip_ui_update(void);
#define TITLE_COLOR L"<Color=0.99,0.85,0.57>"
#define DETAIL_COLOR L"<Color=0.79,0.84,0.92>"
#define BODY_COLOR L"<Color=1,1,1>"
static const wchar_t*MARK=TITLE_COLOR;
static U m0(U r,U s){return((M0)(base+r))(s,0);}static U m1(U r,U s,U a){return((M1)(base+r))(s,0,a);}static U m2(U r,U s,U a,U b){return((M2)(base+r))(s,0,a,b);}
static int readable(U p,U n){MEMORY_BASIC_INFORMATION m;return p&&p+n>=p&&VirtualQuery((void*)p,&m,sizeof(m))&&m.State==MEM_COMMIT&&!(m.Protect&(PAGE_NOACCESS|PAGE_GUARD))&&p+n<=(U)m.BaseAddress+m.RegionSize;}
static void release(U text){if(text)m0(0x21375,text-16);}
static void assign(U dest,const wchar_t*s){m1(0x205de,dest,(U)s);}
static void append(U dest,const wchar_t*s){m2(0x20bf0,dest,(U)s,(U)wcslen(s));}
/* The native <Font=...> resolver reads the same registry and returns
 * definition+0x1c. The final RText metrics call reads handle+0x2c2. */
static U font_definition(const wchar_t*id){
 U manager=P(base,0x5f3fb4),registry,key=0,definition;
 if(!manager||!readable(manager,0x3c8))return 0;
 registry=P(manager,0x3c4);if(!readable(registry,0x10))return 0;
 assign((U)&key,id);if(!key)return 0;
 definition=m1(0x2edb9,registry,key);release(key);
 return readable(definition,0x20)?definition:0;
}
static int font_ready(const wchar_t*id){
 U definition=font_definition(id),handle=definition?P(definition,0x1c):0;
 return readable(handle,0x2c4);
}
static int equal(const wchar_t*a,const wchar_t*b){return a&&b&&wcscmp(a,b)==0;}
static int equal_id(const wchar_t*a,const wchar_t*b){if(!a||!b)return 0;while(*a&&*b){U x=*a++,y=*b++;if(x>='A'&&x<='Z')x+=32;if(y>='A'&&y<='Z')y+=32;if(x!=y)return 0;}return *a==*b;}
static void append_summon_cards(U builder,U ability,U caster){
 const wchar_t*id,*owner;
 wchar_t marker[64];
 U i,index=sizeof(summon_rows)/sizeof(*summon_rows);
 if(summon_preview_building||!readable(ability,0x14))return;
 id=(wchar_t*)P(ability,8);
 owner=readable(caster,0x14)?(wchar_t*)P(caster,8):0;
 if(!id||!*id)return;
 for(i=0;i<sizeof(summon_rows)/sizeof(*summon_rows);i++){
  if(!equal_id(id,summon_rows[i].ability))continue;
  if(equal_id(owner,summon_rows[i].caster)){index=i;break;}
  if(!*summon_rows[i].caster)index=i;
 }
 if(index>=sizeof(summon_rows)/sizeof(*summon_rows))return;
 swprintf(marker,L"<PawSummon=%u>",index);
 append(builder,marker);
}
static int in_game(void){U w=P(base,0x5f3fb8),s=P(base,0x5f3fe4);return w&&s&&P(s,0xf0)==2;}
static const wchar_t*tr(const wchar_t*key){U text=0,p,manager=P(base,0x5f3fd8);const wchar_t*result=L"";if(!manager)return result;assign((U)&text,key);p=m2(0x71800,manager,(U)&text,base+0x6029c4);if(p&&P(p,0))result=(const wchar_t*)P(p,0);release(text);return result;}
static U portrait_for(U tip){U i;for(i=0;i<portrait_count;i++)if(portraits[i].tip==tip)return portraits[i].portrait;return 0;}
static U portrait_texture(U tip,U texture,int update){
 U i;
 for(i=0;i<portrait_count;i++)if(portraits[i].tip==tip){
  if(update)portraits[i].texture=texture;
  return portraits[i].texture;
 }
 return 0;
}
static U FC create_tip(U self,U unused){U result=((M0)hooks[0].trampoline)(self,0),name=0,picture;const wchar_t*panel=(wchar_t*)P(self,0x1c);(void)unused;
 if(GetCurrentThreadId()!=thread||(!equal(panel,L"ToolTipGame")&&
    !equal(panel,L"PawPinnedTooltip")&&!equal(panel,L"PawSummonPreview")))return result;
 assign((U)&name,L"PawTooltipPortrait");picture=((C2)(base+0x9a864))((U)&name,0);release(name);
 if(picture){U i;for(i=0;i<portrait_count;i++)if(portraits[i].tip==self)break;if(i==portrait_count&&portrait_count<8)portrait_count++;
  if(i<8){U font=font_definition(L"paws_tip_title");portraits[i].tip=self;portraits[i].portrait=picture;m2(0x2b7486,self,picture,0);m1(0x2b7271,picture,0);host->log("tooltip-style","PORTRAIT_CREATED tip=%08x picture=%08x titleFont=%08x size=%u handle=%08x",self,picture,font,font?P(font,0x18):0,font?P(font,0x1c):0);}
 }
 if(equal(panel,L"PawPinnedTooltip")||equal(panel,L"ToolTipGame"))
  create_summon_widgets(self,equal(panel,L"PawPinnedTooltip"));
 return result;
}
static U FC title(U builder,U unused,U def){U result=((M1)hooks[1].trampoline)(builder,0,def),registry,known,i;const wchar_t*name;(void)unused;
 if(builder==last_title_builder)last_title_actor=0;
 if(GetCurrentThreadId()!=thread||!in_game()||!def||!readable(def,0x14)||!P(def,8)||!P(def,0x10))return result;
 registry=P(base,0x5f3fb4);registry=registry?P(registry,0xc):0;if(!registry)return result;
 known=m1(0x2edb9,registry,P(def,8));if(known!=def||!readable(def,0x178))return result;
 last_title_builder=builder;last_title_actor=def;
 if(depth&&!current_def)current_def=def;
 name=(wchar_t*)P(def,0x10);if(wcslen(name)>=160)return result;
 for(i=0;i<title_count;i++)if(equal(titles[i].title,name))break;
 if(i<title_count){if(titles[i].texture!=P(def,0xf0))titles[i].ambiguous=1;return result;}
 if(title_count<2048){wcscpy(titles[title_count].title,name);titles[title_count].def=def;titles[title_count].texture=P(def,0xf0);title_count++;}return result;
}
static void cache_actor_titles(void){U registry=P(P(base,0x5f3fb4),0xc),i,key=0,def,j;const wchar_t*name;
 if(actor_registry_seen==registry)return;actor_registry_seen=registry;
 for(i=0;i<ACTOR_HINT_COUNT;i++){assign((U)&key,actor_hints[i]);def=m1(0x2edb9,registry,key);if(!def||!readable(def,0x178)||!P(def,0x10))continue;name=(wchar_t*)P(def,0x10);if(wcslen(name)>=160)continue;
  for(j=0;j<title_count;j++)if(equal(titles[j].title,name))break;
  if(j<title_count){if(titles[j].texture!=P(def,0xf0))titles[j].ambiguous=1;continue;}
  if(title_count<2048){wcscpy(titles[title_count].title,name);titles[title_count].def=def;titles[title_count].texture=P(def,0xf0);title_count++;}
 }release(key);
}
static const wchar_t*hint(U def,U owner,U*timing){U i;const wchar_t*id=(wchar_t*)P(def,8),*name=(wchar_t*)P(def,0x10);*timing=0;
 for(i=0;i<HINT_COUNT;i++)if(equal_id(id,hints[i].id)){*timing=hints[i].timing;return tr(hints[i].key);}
 /* Do not borrow another definition's description for a named basic attack. */
 if(owner&&readable(owner,0x14)&&P(owner,8)){
  const wchar_t*actor=(wchar_t*)P(owner,8),*found=L"";U seen=0;
  if(context_manager_seen!=P(base,0x5f3fd8)){
   for(i=0;i<CONTEXT_HINT_COUNT;i++){const wchar_t*s=context_hints[i].name,*localized=s[0]=='#'?tr(s+1):s+(s[0]=='@');wcsncpy(context_names[i],localized,159);context_names[i][159]=0;context_descriptions[i]=tr(context_hints[i].key);}
   context_manager_seen=P(base,0x5f3fd8);
  }
  for(i=0;i<CONTEXT_HINT_COUNT;i++)if(equal_id(actor,context_hints[i].actor)&&equal(name,context_names[i])){
   if(seen&&!equal(found,context_descriptions[i]))return L"";found=context_descriptions[i];*timing=context_hints[i].timing;seen=1;
  }
  if(seen){if(context_count++<1000)host->log("tooltip-style","CONTEXT actor=%ls nativeId=%ls",actor,id?id:L"");return found;}
 }
 if(id&&*id&&!equal_id(id,L"null"))return L"";
 if(text_manager_seen!=P(base,0x5f3fd8)){for(i=0;i<NAME_HINT_COUNT;i++){const wchar_t*source=name_hints[i].name,*localized=source[0]=='#'?tr(source+1):source+(source[0]=='@');wcsncpy(name_cache[i],localized,159);name_cache[i][159]=0;description_cache[i]=tr(name_hints[i].key);}text_manager_seen=P(base,0x5f3fd8);}
 /* Different localization keys can render the same name (Staff, Sword...).
  * A translated-name collision must retain the original native tooltip. */
 for(i=0;i<NAME_HINT_COUNT;i++)if(equal(name,name_cache[i])){if(!name_hints[i].timing){*timing=0;break;}*timing=1;}
 return unique_local_hint(name,name_cache,description_cache,NAME_HINT_COUNT);
}
static U FC ability(U builder,U unused,U actor_ability,U flag){U def=actor_ability?P(actor_ability,4):0,result,timing=0,owner=0;const wchar_t*description=L"";float range,cooldown,radius,mana;TooltipFonts fonts={0};(void)unused;
 if(GetCurrentThreadId()==thread&&in_game()&&def&&(fonts=tooltip_fonts(font_ready)).body){
  owner=current_def;
  if(!owner&&builder==last_title_builder&&last_title_actor&&P(builder,0)){
   const wchar_t*s=(wchar_t*)P(builder,0),*end=wcschr(s,'\n'),*name=(wchar_t*)P(last_title_actor,0x10),*found=name?wcsstr(s,name):0;
   if(found&&(!end||found<end))owner=last_title_actor;
  }
  description=hint(def,owner,&timing);
 }
 if(*description&&(!P(builder,0)||!wcsstr((wchar_t*)P(builder,0),TITLE_COLOR))){
  append(builder,L"\n");append(builder,fonts.title);append(builder,TITLE_COLOR);append(builder,tr(L"paws_tip_abilities"));
  append(builder,fonts.native);append(builder,BODY_COLOR);
 }
 result=((M2)hooks[2].trampoline)(builder,0,actor_ability,flag);
 if(!*description){if(fonts.body)append_summon_cards(builder,def,owner);return result;}
 append(builder,L"\n");append(builder,fonts.detail);append(builder,DETAIL_COLOR);append(builder,description);
 range=((F1)(base+0x1fb6b9))(actor_ability,0,0);cooldown=((F1)(base+0x1fb5bd))(actor_ability,0,0);radius=F(def,0x38);mana=F(def,0x40);
 append(builder,L"\n");
 if(range>0&&range<100000){swprintf(temporary,L"%ls: %.3g %ls",tr(L"paws_tip_range"),(double)range,tr(L"paws_tip_m"));append(builder,temporary);}
 if(radius>0&&radius<100000){swprintf(temporary,L"  %ls: %.3g %ls",tr(L"paws_tip_radius"),(double)radius,tr(L"paws_tip_m"));append(builder,temporary);}
 if(timing&&cooldown>0&&cooldown<100000){swprintf(temporary,L"\n%ls: %.3g %ls",tr(L"paws_tip_cooldown"),(double)cooldown,tr(L"paws_tip_s"));append(builder,temporary);}
 if(mana>0&&mana<100000){swprintf(temporary,L"  %ls: %.3g",tr(L"paws_tip_mana"),(double)mana);append(builder,temporary);}
 if(P(def,0x50)&&P(def,0x50)<1000){swprintf(temporary,L"  %ls: %u",tr(L"paws_tip_maxTargets"),P(def,0x50));append(builder,temporary);}
 append(builder,fonts.native);append(builder,BODY_COLOR L"\n");
 append_summon_cards(builder,def,owner);
 return result;
}
static U FC ability_list(U builder,U unused,U def,U context){U before=current_def,result,i,shown=0;const wchar_t*id;TooltipFonts fonts;(void)unused;
 if(GetCurrentThreadId()!=thread||!in_game()||!(fonts=tooltip_fonts(font_ready)).body)return((M2)hooks[5].trampoline)(builder,0,def,context);
 current_def=def;result=((M2)hooks[5].trampoline)(builder,0,def,context);current_def=before;
 if(!def||!readable(def,0x14)||!P(def,8))return result;id=(wchar_t*)P(def,8);
 for(i=0;i<TRAIT_HINT_COUNT;i++)if(equal_id(id,trait_hints[i].actor)){
  const wchar_t*s=trait_hints[i].name,*name=s[0]=='#'?tr(s+1):s+(s[0]=='@'),*detail=tr(trait_hints[i].key);
  if(!*detail)continue;
  if(!shown++){append(builder,L"\n");append(builder,fonts.title);append(builder,TITLE_COLOR);append(builder,tr(L"paws_tip_traits"));append(builder,L"\n");}
  append(builder,fonts.detail);append(builder,DETAIL_COLOR);if(*name){append(builder,name);append(builder,L": ");}append(builder,detail);append(builder,L"\n");
 }
 if(shown){append(builder,fonts.native);append(builder,BODY_COLOR L"\n");}return result;
}
static void cat(const wchar_t*s){size_t have=wcslen(output),n=wcslen(s);if(have+n<65535)memcpy(output+have,s,(n+1)*sizeof(wchar_t));}
static int starts(const wchar_t*s,const wchar_t*prefix){return wcsncmp(s,prefix,wcslen(prefix))==0;}
static void strip_title(const wchar_t*s){U n=0;while(*s&&*s!='\n'&&n<1023){if(*s=='<'){const wchar_t*end=wcschr(s,'>');if(end){s=end+1;continue;}}plain[n++]=*s++;}plain[n]=0;}
static void format(U self,U def){const wchar_t*raw=(wchar_t*)P(self,0x8c),*line,*end;wchar_t hotkey[128]={0};U picture=portrait_for(self),i;float scale=1;int has_picture=0;TooltipFonts fonts;
 if(!raw||!*raw||wcsncmp(raw,MARK,wcslen(MARK))==0)return;
 fonts=tooltip_fonts(font_ready);
 if(!fonts.body){if(picture)m1(0x2b7271,picture,0);return;}
 wcsncpy(copy,raw,65535);copy[65535]=0;strip_title(copy);
 if(plain[0]=='('&&(end=wcschr(plain,')'))&&end[1]&&(U)(end-plain)<127){wcsncpy(hotkey,plain+1,end-plain-1);hotkey[end-plain-1]=0;memmove(plain,end+1,(wcslen(end+1)+1)*sizeof(wchar_t));}
 if(!def){cache_actor_titles();for(i=0;i<title_count;i++)if(!titles[i].ambiguous&&equal(titles[i].title,plain)){def=titles[i].def;break;}}
 if(picture&&def&&P(def,0xf0)){m2(0x2b8d4b,picture,P(def,0xf0),0);has_picture=1;}
 if(picture){m1(0x2b7271,picture,has_picture);portrait_texture(self,has_picture?P(def,0xf0):0,1);}
 output[0]=0;cat(MARK);cat(fonts.title);
 if(has_picture){scale=((F0)(base+0x2bcff6))(P(base,0x5f3fc0),0);if(!(scale>0&&scale<10))scale=1;swprintf(temporary,L"<SetX=%u>",(U)(44*scale));cat(temporary);}
 cat(plain);cat(fonts.body);cat(BODY_COLOR L"\n");if(has_picture)cat(L" \n \n");else cat(L"\n");
 if(*hotkey){cat(fonts.detail);cat(DETAIL_COLOR);cat(tr(L"paws_tip_hotkey"));cat(L": ");cat(hotkey);cat(L"\n");cat(fonts.body);cat(BODY_COLOR);}
 line=wcschr(copy,'\n');if(line)line++;else line=copy+wcslen(copy);
 while(*line=='\n')line++;
 while(*line){
  if(starts(line,L"<Font=")&&(end=wcschr(line,L'>'))){
   const wchar_t*active=0;
   if(starts(end+1,TITLE_COLOR)||starts(line,TOOLTIP_FONT_TAG(TOOLTIP_TITLE_FONT)))active=fonts.title;
   else if(starts(end+1,DETAIL_COLOR)||starts(line,TOOLTIP_FONT_TAG(TOOLTIP_DETAIL_FONT)))active=fonts.detail;
   else if(starts(line,TOOLTIP_FONT_TAG(TOOLTIP_TINY_FONT))||starts(line,TOOLTIP_FONT_TAG(TOOLTIP_SMALL_FONT))||starts(line,TOOLTIP_FONT_TAG(TOOLTIP_BODY_FONT)))active=fonts.body;
   if(active){cat(active);line=end+1;continue;}
  }
  /* Native resource/combat glyphs are stored per stock font directory. Keep
   * their original tiny font rather than displaying a missing-glyph marker. */
  if(native_icon(*line)){wchar_t icon[2]={*line,0};cat(fonts.native);cat(icon);cat(fonts.body);line++;continue;}
  end=line+1;while(*end&&*end!='<'&&!native_icon(*end))end++;{size_t n=end-line,have=wcslen(output);if(have+n>=65535)break;memcpy(output+have,line,n*sizeof(wchar_t));output[have+n]=0;}line=end;
 }
 if(wcsstr(output,SUMMON_MARKER)){
  expand_summon_markers(copy,output);
  assign(self+0x8c,copy);
 }else assign(self+0x8c,output);
 if(style_count++<1000)host->log("tooltip-style","STYLED tip=%08x source=%08x def=%08x chars=%u picture=%u title=%ls body=%ls detail=%ls",self,P(self,0x74),def,(U)wcslen(output),has_picture,fonts.title,fonts.body,fonts.detail);
}
static U FC set_text(U self,U unused,U rectangle,U text,U context){U before=current_def,result;(void)unused;
 if(GetCurrentThreadId()!=thread||!in_game())return((M3)hooks[3].trampoline)(self,0,rectangle,text,context);
 depth++;current_def=0;result=((M3)hooks[3].trampoline)(self,0,rectangle,text,context);depth--;
 if(!busy){busy=1;format(self,current_def);if(P(self,0x24)&1)m0(0x2aa7d4,self);busy=0;}
 current_def=before;return result;
}
static void measured(U self,float width,float*size){U label=P(self,0x88),ve=label?P(label,0x6c):0,font=ve?P(ve,0xcc):0;union{float f;U u;}w;
 size[0]=size[1]=0;if(!readable(font,0x2c4))return;w.f=width-2*F(self,0xb4);((Measure)(base+0x1b0f17))(self+0x8c,(U)size,font,0,0,w.u,0,0);
}
static U recruit_editor(U widget){
 U i;
 /* Both organization-editor definitions are constructed by the same native class. */
 for(i=0;i<16&&readable(widget,12);i++){
  if(P(widget,0)==base+0x4a4f3c)return widget;
  widget=P(widget,8);
 }
 return 0;
}
static int recruit_source(U self){return recruit_editor(P(self,0x74))!=0;}
static U float_arg(float value){union{float f;U u;}bits;bits.f=value;return bits.u;}
#include "pinned_tooltip.h"
#include "summon_card_widgets.h"
static CandidatePage read_candidate_page(U bank){
 return (CandidatePage){P(bank,0x18),P(bank,4),P(bank,0x10)};
}
static U FC refresh_candidate_page(U panel,U unused){
 U result=((M0)hooks[6].trampoline)(panel,0);
 CandidatePage regular=read_candidate_page(panel+0x74),builders=read_candidate_page(panel+0x94);
 int more=candidate_page_has_next(regular)||candidate_page_has_next(builders);
 (void)unused;
 if(P(panel,0xb8))m1(0x2b7271,P(panel,0xb8),more);
 return result;
}
static U FC next_candidate_page(U panel,U unused){
 CandidatePage regular=read_candidate_page(panel+0x74),builders=read_candidate_page(panel+0x94);
 (void)unused;
 advance_candidate_pages(&regular,&builders);
 if(P(panel,0x8c)==regular.first&&P(panel,0xac)==builders.first)return 0;
 P(panel,0x8c)=regular.first;
 P(panel,0xac)=builders.first;
 return m0(0x115baf,panel);
}
static LRESULT CALLBACK tooltip_window_proc(HWND hwnd,UINT message,WPARAM wp,LPARAM lp){
 WNDPROC previous=previous_wndproc;
 if(message==WM_TIMER&&wp==tooltip_timer){
  tooltip_ui_update();
  return 0;
 }
 if(GetForegroundWindow()==hwnd){
  if(message==WM_MBUTTONDOWN&&pin_middle_click(hwnd,lp))return 0;
  if(message==WM_MBUTTONUP&&pin_middle_release())return 0;
  if(message==WM_LBUTTONDOWN||message==WM_RBUTTONDOWN||
     message==WM_LBUTTONDBLCLK||message==WM_RBUTTONDBLCLK)pin_outside_click(hwnd,lp);
  if(message==WM_MOUSEWHEEL){
   int delta=(short)HIWORD(wp);
   if(pin_mouse_wheel(hwnd,lp,delta))return 0;
  }
 }
 if(message==WM_NCDESTROY){
  KillTimer(hwnd,tooltip_timer);
  wheel_window=0;
  previous_wndproc=0;
 }
 return CallWindowProcW(previous,hwnd,message,wp,lp);
}
static void bind_tooltip_wheel(void){
 HWND hwnd=GetActiveWindow();
 DWORD pid;
 if(wheel_window||!hwnd||GetWindowThreadProcessId(hwnd,&pid)!=thread||pid!=GetCurrentProcessId())return;
 previous_wndproc=(WNDPROC)SetWindowLongPtrW(hwnd,GWLP_WNDPROC,(LONG_PTR)tooltip_window_proc);
 if(previous_wndproc){
  wheel_window=hwnd;
  if(!SetTimer(hwnd,tooltip_timer,16,0)){
   SetWindowLongPtrW(hwnd,GWLP_WNDPROC,(LONG_PTR)previous_wndproc);
   wheel_window=0;
   previous_wndproc=0;
  }
 }
}
static float recruit_height(void*context,float width){
 U self=(U)context;
 float size[2];
 measured(self,width,size);
 return size[1]>0?size[1]+2*F(self,0xb8)+.5f:0;
}
static void recruit_layout(U self,U owner){
 U viewport=P(base,0x5f94d0),wr,hr,frame=P(self,0x10),label=P(self,0x88),view,clip,flags;
 float pad_x=F(self,0xb4),pad_y=F(self,0xb8),width,height;
 TooltipRect original,box;
 if(!readable(viewport,0x90)||!readable(frame,0x20)||!readable(label,0x70))return;
 wr=P(viewport,0x88);hr=P(viewport,0x8c);
 if(!readable(wr,4)||!readable(hr,4))return;
 width=F(wr,0);height=F(hr,0);
 original=(TooltipRect){F(frame,0x10),F(frame,0x14),F(frame,0x18),F(frame,0x1c)};
 if(!recruit_tooltip_fit(original,width,height,B(owner,0x90)&&B(owner,0xa4),
                         recruit_height,(void*)self,&box))return;
 view=P(label,0x6c);clip=readable(view,0xb4)?P(view,0xb0):0;flags=readable(clip,4)?P(clip,0):0;
 if(!readable(flags,0x99))return;
 B(flags,0x98)=1;
 m2(0x2b701c,self,float_arg(box.x),float_arg(box.y));
 m2(0x2b70ee,self,float_arg(box.width),float_arg(box.height));
 m2(0x2b701c,label,float_arg(pad_x),float_arg(pad_y));
 m2(0x2b70ee,label,float_arg(box.width-2*pad_x),float_arg(box.height-2*pad_y));
 ((M1)P(P(label,0),0xc8))(label,0,self+0x8c);
}
static U native_layout(U self,U owner){U result,i;float old_width,width=360,size[2],available,max_width;static const float widths[]={360,440,520,640,760,900};
 if(!owner||!in_game()||!B(owner,0x90)||!P(self,0x8c)||!starts((wchar_t*)P(self,0x8c),MARK)||!tooltip_fonts(font_ready).body)return((M0)hooks[4].trampoline)(self,0);
 old_width=F(owner,0x9c);available=F(owner,0x98)-12;max_width=F(owner,0x94)-8;
 for(i=0;i<6;i++){width=widths[i]<max_width?widths[i]:max_width;measured(self,width,size);if(size[1]+2*F(self,0xb8)<=available||width==max_width)break;}
 F(owner,0x9c)=width;result=((M0)hooks[4].trampoline)(self,0);F(owner,0x9c)=old_width;
 if(F(P(self,0x10),0x14)<0)host->log("tooltip-style","OVERSIZE tip=%08x width=%.2f measured=%.2f available=%.2f",self,(double)width,(double)size[1],(double)available);
 return result;
}
static U FC layout(U self,U unused){
 U manager=P(base,0x5f3fc0),ref=manager?P(manager,0x8c):0,owner=ref?P(ref,0):0,result;
 (void)unused;
 result=native_layout(self,owner);
 if(GetCurrentThreadId()==thread&&in_game()&&P(self,0x74)&&P(self,0x8c)&&
    starts((wchar_t*)P(self,0x8c),MARK))live_tooltip=self;
 if(owner&&in_game()&&P(self,0x8c)&&starts((wchar_t*)P(self,0x8c),MARK)&&
    recruit_source(self)&&tooltip_fonts(font_ready).body)recruit_layout(self,owner);
 if(GetCurrentThreadId()==thread&&in_game()&&equal((wchar_t*)P(self,0x1c),L"ToolTipGame"))
  queue_hover_summon_cards(self);
 return result;
}
static int updating_tooltips;
static void tooltip_ui_update(void){
 if(updating_tooltips||GetCurrentThreadId()!=thread)return;
 updating_tooltips=1;
 update_hover_summon_cards();
 pin_tick();
 updating_tooltips=0;
}
static int write(U at,const void*bytes,U count){DWORD old,restore;if(!VirtualProtect((void*)at,count,PAGE_EXECUTE_READWRITE,&old))return 0;memcpy((void*)at,bytes,count);VirtualProtect((void*)at,count,old,&restore);FlushInstructionCache(GetCurrentProcess(),(void*)at,count);return 1;}
static int prepare(U i,U rva,U n,U callback,int handler){unsigned char*memory;U at=base+rva;unsigned char expected[6];hooks[i].at=at;hooks[i].n=n;
 if(handler){expected[0]=0xb8;*(U*)(expected+1)=base+(U)handler;if(n!=5||memcmp((void*)at,expected,5))return 0;}
 memcpy(hooks[i].before,(void*)at,n);memory=VirtualAlloc(0,32,MEM_COMMIT|MEM_RESERVE,PAGE_EXECUTE_READWRITE);if(!memory)return 0;memcpy(memory,(void*)at,n);memory[n]=0xe9;*(int*)(memory+n+1)=at+n-((U)memory+n+5);hooks[i].trampoline=memory;
 (void)callback;return 1;
}
__declspec(dllexport)int __cdecl K2Plugin_Start(const Host*h){wchar_t marker[MAX_PATH];U i;U callbacks[8]={(U)create_tip,(U)title,(U)ability,(U)set_text,(U)layout,(U)ability_list,(U)refresh_candidate_page,(U)next_candidate_page};unsigned char bytes[16];
 if(!h||h->api!=1||wcslen(h->gameDir)>MAX_PATH-50)return 1;swprintf(marker,L"%ls\\paws-unified-tooltips.enabled",h->gameDir);if(GetFileAttributesW(marker)==INVALID_FILE_ATTRIBUTES)return 1;
 host=h;base=h->exeBase;thread=GetCurrentThreadId();
 if(memcmp((void*)(base+0xe77e1),"\x8b\x44\x24\x04\x85\xc0",6)||memcmp((void*)(base+0x2aa7d4),"\x55\x8b\xec\x83\xe4\xf0",6))return 1;
 if(memcmp((void*)(base+0x18279a),"\x8b\x89\xc4\x03\x00\x00\xe8\x14\xc6\xea\xff\x85\xc0\x74\x03\x8b\x40\x1c\xc2\x04\x00",21))return 1;
 if(memcmp((void*)(base+0x115baf),"\x55\x8b\xec\x51\x53",5)||
    memcmp((void*)(base+0x115b91),"\x56\x8b\xf1\x8d\x4e\x74",6))return 1;
 if(!prepare(0,0x2aa6b1,5,callbacks[0],0x4440e9)||!prepare(1,0xe77e1,6,callbacks[1],0)||!prepare(2,0xe99aa,5,callbacks[2],0x424410)||!prepare(3,0x2aa15b,5,callbacks[3],0x444086)||!prepare(4,0x2aa7d4,6,callbacks[4],0)||!prepare(5,0xe989b,5,callbacks[5],0x4243e7)||!prepare(6,0x115baf,5,callbacks[6],0)||!prepare(7,0x115b91,6,callbacks[7],0))return 1;
 for(i=0;i<8;i++){memset(bytes,0x90,hooks[i].n);bytes[0]=0xe9;*(int*)(bytes+1)=callbacks[i]-(hooks[i].at+5);if(!write(hooks[i].at,bytes,hooks[i].n)){while(i-- >0)write(hooks[i].at,hooks[i].before,hooks[i].n);return 1;}}
 host->log("tooltip-style","READY native tooltip and candidate page guards; hints=%u traits=%u; no simulation changes",HINT_COUNT,TRAIT_HINT_COUNT);return 0;
}
__declspec(dllexport)void __cdecl K2Plugin_Tick(void){
 if(GetCurrentThreadId()!=thread)return;
 if(!wheel_window&&in_game()&&P(base,0x5f92f4)==4)bind_tooltip_wheel();
}
