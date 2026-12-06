/* Kohan II 1.3.72: restore native cosmetic health FX once after world loading.
 * Does not write health, simulation flags, orders, RNG or network state.
 * Ordinary health changes and FX ownership/visibility stay in the native engine. */
#include <windows.h>
#include <stdint.h>
#include <stdio.h>
#include <wchar.h>
#define U unsigned
#define FC __attribute__((fastcall))
typedef struct {U api;uintptr_t exeBase;const wchar_t *gameDir,*modsDir;void(__cdecl*log)(const char*,const char*,...);} Host;
typedef void(FC*HealthFX)(U,U,U,const float*,float,float,const float*);
static const Host*host;static U base,lastWorld;static DWORD mainThread;
static int readable(U p,U n){MEMORY_BASIC_INFORMATION m;return p&&p+n>=p&&VirtualQuery((void*)p,&m,sizeof(m))&&m.State==MEM_COMMIT&&!(m.Protect&(PAGE_GUARD|PAGE_NOACCESS))&&p+n<=(U)m.BaseAddress+m.RegionSize;}
static U word(U p){return readable(p,4)?*(U*)p:0;}
static int named(U p,const wchar_t*s){return readable(p,(U)((wcslen(s)+1)*2))&&!wcscmp((wchar_t*)p,s);}
static int our_fx(U d){U node=word(d+0x29c),n=0,found=0,p,v;while(node&&n++<64){p=word(node);v=word(p+0x3c);if(word(p)==base+0x50814c&&word(p+0x30)==0&&(named(word(v+8),L"paws_siege_damage_fire_01")||named(word(v+8),L"paws_siege_damage_fire_02")||named(word(v+8),L"paws_siege_damage_fire_small_01")||named(word(v+8),L"paws_siege_damage_fire_small_02")))found++;node=word(node+4);}return found==2;}
__declspec(dllexport)int __cdecl K2Plugin_Start(const Host*h){wchar_t marker[MAX_PATH];
 if(!h||h->api!=1||wcslen(h->gameDir)>MAX_PATH-50)return 1;
 swprintf(marker,L"%ls\\paws_siege_damage_fire.enabled",h->gameDir);if(GetFileAttributesW(marker)==INVALID_FILE_ATTRIBUTES)return 1;
 host=h;base=h->exeBase;mainThread=GetCurrentThreadId();
 if(*(unsigned char*)(base+0x2c5304)!=0xb8||memcmp((void*)(base+0x2c530e),"\x51\x53\x56\x57\x8b\xf9",6))return 1;
 host->log("siege-fire","READY native cosmetic health-FX replay; no simulation writes");return 0;
}
__declspec(dllexport)void __cdecl K2Plugin_Tick(void){U w,s,registry,i,a,b,d,count=0;float hp,maximum,ratio,zero[3]={0,0,0};
 if(GetCurrentThreadId()!=mainThread)return;
 w=word(base+0x5f3fb8);s=word(base+0x5f3fe4);
 if(word(base+0x5f92f4)!=4||word(s+0xf0)!=2||!w){lastWorld=0;return;}
 if(lastWorld==w)return;
 registry=word(base+0x5ef72c);if(!readable(registry,0x60004)||!readable(word(w+0x138),1)||*(unsigned char*)word(w+0x138))return;
 lastWorld=w;
 for(i=1;i<65536;i++){
  a=*(U*)(registry+0x20004+4*i);if(!readable(a,0x104)||(word(a+8)&3))continue;
  d=word(a+4);b=word(a+0x60);if(!readable(b,0x18)||!our_fx(d))continue;
  hp=*(float*)(b+0x10);maximum=*(float*)(b+0x14);if(!(maximum>0&&hp>0))continue;ratio=hp/maximum;if(!(ratio<=.6f))continue;
  ((HealthFX)(base+0x2c5304))(d+0x29c,0,a,(float*)(a+0x20),1.f,ratio,zero);count++;
 }
 host->log("siege-fire","WORLD_READY restored native health FX on %u damaged siege units",count);
}
