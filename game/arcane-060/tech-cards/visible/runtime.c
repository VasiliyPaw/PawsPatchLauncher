/* Technology cards preview the selected host's full catalogue. Native city
 * roster/property predicates and recruitment tooltip formatter are reused.
 * No orders, fog, owners, recruitment rules, RNG or saved state are changed. */
#include <windows.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <wchar.h>
#define U unsigned
#define FC __attribute__((fastcall))
#define P(a,o) (*(U*)((U)(a)+(o)))
#define B(a,o) (*(unsigned char*)((U)(a)+(o)))
#include "cards.h"
typedef struct {U api;uintptr_t exeBase;const wchar_t *gameDir,*modsDir;void(__cdecl*log)(const char*,const char*,...);} Host;
typedef U(FC*M0)(U,U);
typedef U(FC*M1)(U,U,U);
typedef U(FC*M2)(U,U,U,U);
typedef U(__cdecl*C1)(U);
typedef U(__cdecl*C2)(U,U);
typedef U(__cdecl*C6)(U,U,U,U,U,U);
static const Host*host;
static U base,main_thread,display,heading;
static U card_widgets[CARD_COUNT],locked_widgets[CARD_COUNT];
static U locked_tooltip_def[CARD_COUNT];
static U unit_defs[VARIANT_COUNT],tech_defs[VARIANT_COUNT],definitions,world_seen;
static U shown_actor,shown_owner,shown_local,shown_mask,shown_available,description_hidden;
static DWORD next_refresh;
static U m0(U r,U self){return((M0)(base+r))(self,0);}
static U m1(U r,U self,U a){return((M1)(base+r))(self,0,a);}
static U m2(U r,U self,U a,U b){return((M2)(base+r))(self,0,a,b);}
static U label(U parent,const wchar_t*name){U text=0,w;m1(0x205de,(U)&text,(U)name);w=((C2)(base+0x81d30))((U)&text,0);if(text)m0(0x21375,text-16);if(w)m2(0x2b7486,parent,w,0);return w;}
static U __cdecl create(U arg){U self=((C1)(base+0xde7d0))(arg),i;wchar_t name[64];
 if(!self||GetCurrentThreadId()!=main_thread)return self;
 display=self;shown_actor=shown_owner=shown_local=shown_mask=shown_available=description_hidden=0;next_refresh=0;heading=label(self,L"PawTechHeading");
 memset(locked_tooltip_def,0,sizeof(locked_tooltip_def));
 for(i=0;i<CARD_COUNT;i++){
  swprintf(name,L"PawTechCard%u",i);card_widgets[i]=label(self,name);
  swprintf(name,L"PawTechLockedCard%u",i);locked_widgets[i]=label(self,name);
  if(card_widgets[i])m1(0x2b7271,card_widgets[i],0);
  if(locked_widgets[i])m1(0x2b7271,locked_widgets[i],0);
 }
 host->log("tech-cards","CREATED cards=%u widget=%08x",CARD_COUNT,self);return self;
}
static int equal(const wchar_t*a,const wchar_t*b){U i;if(!a||!b)return 0;for(i=0;i<128;i++){if(a[i]!=b[i])return 0;if(!a[i])return 1;}return 0;}
static U find(U registry,const wchar_t*id){U text=0,result=0;if(!registry)return 0;m1(0x205de,(U)&text,(U)id);if(text){result=m1(0x2edb9,registry,text);m0(0x21375,text-16);}return result;}
static void resolve(U world){U defs=P(base,0x5f3fb4),i;if(definitions==defs&&world_seen==world)return;definitions=defs;world_seen=world;
 memset(locked_tooltip_def,0,sizeof(locked_tooltip_def));
 for(i=0;i<VARIANT_COUNT;i++){unit_defs[i]=defs?find(P(defs,0xc),variants[i].unit):0;tech_defs[i]=defs?find(P(defs,0x464),variants[i].property):0;}
}
/* Same required-properties AND/ANY logic as 0046c04c. Do not test actual
 * constructed buildings or money: an unlocked unit may still need a barracks.
 * No missing-requirement lists are allocated by this read-only predicate. */
static int properties(U def,U city,U local){U filter=P(def,0x2c8),node,steps=0,prop,found;int any;
 if(!filter)return 0;node=P(filter,0);any=B(filter,8)!=0;if(!node)return 1;
 for(;node&&steps++<128;node=P(node,4)){prop=P(node,0);if(!prop)return 0;
  found=P(city,0x78)&&m2(0x21c174,P(city,0x78),prop,0);
  if(!found&&(m0(P(P(prop,0),0x18)-base,prop)&255))found=m2(0x236a76,local,prop,0);
  if(any&&found)return 1;if(!any&&!found)return 0;
 }return !node&&!any;
}
static U eligible(U variant,U local){U list=P(local,0x2dc),n=P(local,0x2e0),j,city,container,def=unit_defs[variant],tech=tech_defs[variant];
 if(!def||!tech||n>256||(!list&&n))return 0;
 /* The host may be captured before the native grant notification is applied.
  * Waiting for the actual property prevents an anticipated unlock. */
 if(!m2(0x236a76,local,tech,0))return 0;
 for(j=0;j<n;j++){city=P(list,4*j);
  if(!city||P(city,0)!=base+0x4e5c58||(P(city,8)&1)||P(city,0xe8)!=local||!(container=P(city,0x98)))continue;
  /* 0061f1c3 is the native candidate-city roster predicate used by the
   * recruitment editor (00515991). Includes the possible building tree. */
  if(!(m1(0x21f1c3,container,def)&255))continue;
  /* 0065538e is the native property applicability test, including central
   * buildings inside a settlement. This distinguishes both Mage Tower grants. */
  if(!(((C2)(base+0x25538e))(city,tech)&255)||!properties(def,city,local))continue;
  return city;
 }return 0;
}
static int tooltip(U widget,U def,U city){U text=0,empty1[2]={0,0},empty2[2]={0,0},props=city?m0(0x2277b6,city):0;
 /* Exact cdecl formatter called by native recruitment candidates at 00515019.
  * Empty missing lists omit purchase errors; stats/modifiers/abilities use the
  * same city context as recruitment. Preview uses the native null context
  * and shows base stats, including for a building with a different owner. */
 ((C6)(base+0x117269))((U)&text,def,props,city,(U)empty1,(U)empty2);
 if(!text)return 0;
 m1(0x23fb6,widget+0x40,(U)&text);m0(0x21375,text-16);
 return 1;
}
static void FC tick(U self,U unused){
 U actor=0,def=0,i,j,world,local=0,owner=0,id=0,mask=0,available=0,count=0;
 U selected[CARD_COUNT]={0},cities[CARD_COUNT]={0};int index=-1,refresh;(void)unused;
 m0(0xd8f2d,self);if(self!=display||GetCurrentThreadId()!=main_thread)return;
 world=P(base,0x5f3fb8);
 if(!world)world_seen=0;
 if(world&&P(self,8)&&(actor=((C1)(base+0xd7b38))(self+0x78))!=0&&(def=P(actor,4))!=0){
  id=P(actor,0x14);owner=P(actor,0xe8);if(P(base,0x5f3fc0))local=m0(0x2be624,P(base,0x5f3fc0));
  for(i=0;i<TECH_COUNT;i++)if(equal((const wchar_t*)P(def,8),techs[i].id)){index=(int)i;break;}
 }
 refresh=id!=shown_actor||owner!=shown_owner||local!=shown_local||(index>=0&&world!=world_seen)||(int)(GetTickCount()-next_refresh)>=0;
 if(refresh){
  if(index>=0){
   U first=techs[index].first,end=first+techs[index].count;
   resolve(world);
   for(i=0;i<VARIANT_COUNT;i++){
    j=variants[i].card;
    if(j<first||j>=end||!unit_defs[i]||cities[j])continue;
    if(!selected[j])selected[j]=unit_defs[i];
    if(local&&owner==local&&(cities[j]=eligible(i,local)))selected[j]=unit_defs[i];
   }
  }
  for(i=0;i<CARD_COUNT;i++){
   U unlocked=selected[i]&&cities[i]&&card_widgets[i];
   U locked=selected[i]&&!unlocked&&locked_widgets[i];
   if(card_widgets[i])m1(0x2b7271,card_widgets[i],unlocked);
   if(locked_widgets[i])m1(0x2b7271,locked_widgets[i],locked);
   if(unlocked||locked){
    if(unlocked)tooltip(card_widgets[i],selected[i],cities[i]);
    else if(locked_tooltip_def[i]!=selected[i]&&tooltip(locked_widgets[i],selected[i],0))
     locked_tooltip_def[i]=selected[i];
    mask|=1u<<i;count++;
    if(unlocked)available|=1u<<i;
   }
  }
  if(mask!=shown_mask||available!=shown_available||id!=shown_actor||owner!=shown_owner||local!=shown_local){
   host->log("tech-cards","DISPLAY index=%d actor=%u owner=%u local=%u mask=%08x available=%08x count=%u",index,id,owner?P(owner,0x14):0,local?P(local,0x14):0,mask,available,count);
   for(i=0;i<CARD_COUNT;i++)if(mask&(1u<<i)){
    U widget=cities[i]&&card_widgets[i]?card_widgets[i]:locked_widgets[i];
    const wchar_t*hint=(const wchar_t*)P(widget,0x40);
    host->log("tech-cards","CARD index=%u unit=%ls city=%u tooltipChars=%u",i,(wchar_t*)P(selected[i],8),cities[i]?P(cities[i],0x14):0,hint?(U)wcslen(hint):0);
   }
  }
  shown_mask=mask;shown_available=available;shown_actor=id;shown_owner=owner;shown_local=local;next_refresh=GetTickCount()+500;
 }
 if(heading)m1(0x2b7271,heading,shown_mask!=0);
 /* Only a tech catalogue occupies the stock description's space. */
 if(P(self,0xa8)){
  if(shown_mask){m1(0x2b7271,P(self,0xa8),0);description_hidden=1;}
  else if(description_hidden){m1(0x2b7271,P(self,0xa8),def&&P(def,0x30)&&*(wchar_t*)P(def,0x30));description_hidden=0;}
 }
}
static int write(U at,const void*bytes,U count){DWORD old,restore;if(!VirtualProtect((void*)at,count,PAGE_EXECUTE_READWRITE,&old))return 0;memcpy((void*)at,bytes,count);VirtualProtect((void*)at,count,old,&restore);FlushInstructionCache(GetCurrentProcess(),(void*)at,count);return 1;}
__declspec(dllexport)int __cdecl K2Plugin_Start(const Host*h){unsigned char before[5],after[5];U native_tick,new_tick;wchar_t marker[MAX_PATH];
 if(!h||h->api!=1||wcslen(h->gameDir)>MAX_PATH-50)return 1;swprintf(marker,L"%ls\\paws-tech-cards.enabled",h->gameDir);if(GetFileAttributesW(marker)==INVALID_FILE_ATTRIBUTES)return 1;
 host=h;base=h->exeBase;main_thread=GetCurrentThreadId();native_tick=base+0xd8f2d;new_tick=(U)tick;
 before[0]=after[0]=0xe8;*(int*)(before+1)=0xde7d0-0xd7808-5;*(int*)(after+1)=(U)create-(base+0xd7808+5);
 if(memcmp((void*)(base+0xd7808),before,5)||P(base,0x4931fc)!=native_tick){host->log("tech-cards","REFUSED exact native UI signature mismatch");return 1;}
 if(!write(base+0xd7808,after,5))return 1;if(!write(base+0x4931fc,&new_tick,4)){write(base+0xd7808,before,5);return 1;}
 host->log("tech-cards","READY all technology cards; native recruitment tooltips; variants=%u",VARIANT_COUNT);return 0;
}
__declspec(dllexport)void __cdecl K2Plugin_Tick(void){}
