#include "fog_vote_text.h"

static U fog_language(Roads*d){return d->language<6?d->language:0;}
static void fog_notice(Roads*d){
 FogVote*v=&d->fogVote;U format;
 typedef U (*Notice)(U,U,U);
 if(!v->state||v->noticeState==v->state||P(d->image,0x5f92f4)!=4)return;
 v->noticeState=v->state;
 format=str(d,(const W*)fog_notices[fog_language(d)][v->state-1]);
 if(format)((Notice)(d->image+0x1378e2))(d->image+0x5f94f0,0x20,format);
}
static W*fog_text_append(W*out,const W*text){while(*text)*out++=*text++;return out;}
static W*fog_text_number(W*out,U n){W digits[12];U used=0;do{digits[used++]=(W)('0'+n%10);n/=10;}while(n);while(used)*out++=digits[--used];return out;}
static U fog_label(Roads*d,U label,const W*value){U text;
 if(!label||!P(label,0x6c)||!(text=str(d,value)))return 0;
 ((M1)P(P(label,0),0xc8))(label,0,(U)&text);release(d,text);return 1;
}
static void fog_vote_status(Roads*d){
 FogVote*v=&d->fogVote;FogVoteView*f=&d->fogVoteView;
 U flag=fog_switch(d),state=v->state,count=0,yes=v->yes,i,seconds=0,signature;
 const wchar_t**L=fog_labels[fog_language(d)];W buf[192],*end=buf;
 if(!f->status)return;
 if(flag&&B(flag,0))state=FOG_APPROVED;
 if(state==FOG_OPEN){for(i=0;i<v->eligible;i++)count+=(yes>>i)&1;
  if(v->deadline>v->lastTime)seconds=integer(v->deadline-v->lastTime+.999f);
 }else if(state!=FOG_APPROVED&&v->nextStart>v->lastTime)seconds=integer(v->nextStart-v->lastTime+.999f);
 signature=((state+1)<<24)|(v->eligible<<16)|(count<<8)|seconds;
 if(f->textSignature==signature)return;
 end=fog_text_append(end,(const W*)L[4+state]);
 if(state==FOG_OPEN){
  end=fog_text_number(end,count);*end++='/';end=fog_text_number(end,v->eligible);
  *end++='\n';end=fog_text_append(end,(const W*)L[10]);end=fog_text_number(end,seconds);
 }else if(seconds){*end++='\n';end=fog_text_append(end,(const W*)L[11]);end=fog_text_number(end,seconds);}
 *end=0;if(fog_label(d,f->status,buf))f->textSignature=signature;
}
static void FAST fog_activate(U self,U unused){Roads*d=current;U i;
 if(!d||P(self,8)!=d->fogVoteView.panel)return;
 for(i=0;i<3;i++)if(self==d->fogVoteView.buttons[i]){fog_send(d,i+1);return;}
}
static void FAST fog_mouse_release(U self,U unused){Roads*d=current;if(!d)return;
 if(P(self,0x24)&0x100)fog_activate(self,0);m1(d,0x2b8b5d,self,0);
}
static void FAST fog_ui_tick(U self,U unused){Roads*d=current;FogVoteView*f;U i;const wchar_t**L;
 if(!d)return;m0(d,0x2b8a35,self);f=&d->fogVoteView;L=fog_labels[fog_language(d)];
 for(i=0;i<3;i++)if(self==f->buttons[i]&&!(f->initializedLabels&(1u<<i))&&fog_label(d,f->labels[i],(const W*)L[i+1]))f->initializedLabels|=1u<<i;
 if(self==f->buttons[0]){
  if(!(f->initializedLabels&8)&&fog_label(d,f->title,(const W*)L[0]))f->initializedLabels|=8;
  fog_vote_status(d);
 }
}
static U fog_widget_label(Roads*d,const wchar_t*name){U text=str(d,(const W*)name),label;
 label=((C2)(d->image+0x81d30))((U)&text,0);release(d,text);return label;
}
EXPORT U FAST fog_objectives_attach(U self,U unused,U child,U context){
 Roads*d=current;FogVoteView*f;U result,i,name,w,label,proto;
 static const wchar_t*buttons[3]={L"PawFogVoteStart",L"PawFogVoteYes",L"PawFogVoteNo"};
 if(!d)return 0;
 result=((M2)(d->image+0x2b7486))(self,0,child,context);
 f=&d->fogVoteView;f->panel=self;f->textSignature=f->initializedLabels=0;
 for(i=0;i<54;i++)f->vtable[i]=P(d->image,0x504be0+i*4);
 f->vtable[1+0x6c/4]=(U)fog_activate;f->vtable[1+0xcc/4]=(U)fog_mouse_release;f->vtable[1+0xc/4]=(U)fog_ui_tick;
 f->title=fog_widget_label(d,L"PawFogVoteTitle");if(f->title)((M2)(d->image+0x2b7486))(self,0,f->title,0);
 f->status=fog_widget_label(d,L"PawFogVoteStatus");if(f->status)((M2)(d->image+0x2b7486))(self,0,f->status,0);
 for(i=0;i<3;i++){
  f->buttons[i]=0;label=fog_widget_label(d,L"Client");if(!label)continue;
  name=str(d,(const W*)buttons[i]);proto=(U)&name;
  w=((C5)(d->image+0x2b88c0))(proto,1,0,0,label);release(d,name);
  if(!w)continue;
  P(w,0)=(U)(f->vtable+1);f->buttons[i]=w;f->labels[i]=label;
  ((M2)(d->image+0x2b7486))(self,0,w,0);
 }
 return result;
}
