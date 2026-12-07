#include "fog_vote_text.h"

static U fog_language(Roads*d){return d->language<6?d->language:0;}
static W*fog_text_append(W*out,const W*text){while(*text)*out++=*text++;return out;}
static W*fog_text_number(W*out,U n){W digits[12];U used=0;do{digits[used++]=(W)('0'+n%10);n/=10;}while(n);while(used)*out++=digits[--used];return out;}

static void fog_notice(Roads*d,U kingdom,U action){
 typedef U (*Notice)(U,U,U);
 const wchar_t**lines=fog_notices[fog_language(d)];
 W message[256],*end=message;U format;
 if(P(d->image,0x5f92f4)!=4)return;
 if(action){
  U player=bridge_net_issuer(d,kingdom),i;
  const W*name=player?(const W*)P(player,8):0;
  for(i=0;name&&i<56&&name[i];i++){
   W ch=name[i];
   if(ch<32||ch==127)continue;
   if(i==55&&ch>=0xd800&&ch<=0xdbff)break;
   /* The native notice accepts a printf-style format, including player names. */
   if(ch=='%')*end++='%';
   *end++=ch;
  }
  if(end==message)end=fog_text_append(end,(const W*)lines[3]);
 }
 end=fog_text_append(end,(const W*)lines[action==FOG_YES?0:action==FOG_WITHDRAW?1:2]);*end=0;
 format=str(d,message);
 if(format)((Notice)(d->image+0x1378e2))(d->image+0x5f94f0,0x20,format);
}

static U fog_label(Roads*d,U label,const W*value){U text;
 if(!label||!P(label,0x6c)||!(text=str(d,value)))return 0;
 ((M1)P(P(label,0),0xc8))(label,0,(U)&text);release(d,text);return 1;
}
static void fog_vote_status(Roads*d){
 FogVote*v=&d->fogVote;FogVoteView*f=&d->fogVoteView;
 U k=local(d),id=k?P(k,0x14):0,bit=fog_member(v,id),flag=fog_switch(d);
 U revealed=flag&&B(flag,0),hasVoted=!!(v->yes&bit);
 U count=0,i,signature;
 const wchar_t**lines=fog_labels[fog_language(d)];W buf[96],*end=buf;
 for(i=0;i<v->eligible;i++)count+=(v->yes>>i)&1;
 signature=1|(v->eligible<<1)|(count<<7)|(hasVoted<<13)|(revealed<<14)|(fog_language(d)<<15);
 if(f->textSignature==signature)return;
 if(revealed)end=fog_text_append(end,(const W*)lines[5]);
 else{
  end=fog_text_append(end,(const W*)lines[2]);end=fog_text_number(end,count);
  *end++=' ';*end++='/';*end++=' ';end=fog_text_number(end,v->eligible);
 }
 *end=0;
 if(fog_label(d,f->count,buf)&&fog_label(d,f->label,(const W*)lines[revealed?6:hasVoted?4:3]))
  f->textSignature=signature;
}
static void FAST fog_activate(U self,U unused){
 Roads*d=current;FogVoteView*f;U game;
 if(!d)return;f=&d->fogVoteView;
 if(!f->panel||P(self,8)!=f->panel)return;
 if(self==f->button)fog_send(d,0);
 if(self!=f->close)return;
 if(B(f->panel,0xa8)){m0(d,0xe3f66,f->panel);return;}
 game=game_interface(d);
 if(game)m1(d,0xcb280,game,0);
}
static void FAST fog_mouse_release(U self,U unused){
 Roads*d=current;U pressed;
 if(!d)return;
 pressed=P(self,0x24)&0x100;
 m1(d,0x2b8b5d,self,0);
 if(pressed)fog_activate(self,0);
}
static void FAST fog_ui_tick(U self,U unused){
 Roads*d=current;FogVoteView*f;const wchar_t**lines;
 if(!d)return;m0(d,0x2b8a35,self);f=&d->fogVoteView;
 if(self!=f->button||P(self,8)!=f->panel)return;
 lines=fog_labels[fog_language(d)];
 if(!(f->staticLabels&1)&&fog_label(d,f->title,(const W*)lines[0]))f->staticLabels|=1;
 if(!(f->staticLabels&2)&&fog_label(d,f->description,(const W*)lines[1]))f->staticLabels|=2;
 fog_vote_status(d);
}
static U fog_widget_label(Roads*d,const wchar_t*name){
 U text=str(d,(const W*)name),label;
 if(!text)return 0;
 label=((C2)(d->image+0x81d30))((U)&text,0);release(d,text);return label;
}
static U fog_attach_label(Roads*d,U panel,const wchar_t*name){
 U label=fog_widget_label(d,name);
 if(label)((M2)(d->image+0x2b7486))(panel,0,label,0);
 return label;
}
static void fog_bind_button(U button,U*table,U tick){
 U i,original=P(button,0);
 for(i=0;i<54;i++)table[i]=P(original-4,i*4);
 table[1+0x6c/4]=(U)fog_activate;
 table[1+0xcc/4]=(U)fog_mouse_release;
 if(tick)table[1+0xc/4]=(U)fog_ui_tick;
 P(button,0)=(U)(table+1);
}
EXPORT U FAST fog_objectives_attach(U self,U unused,U child,U context){
 Roads*d=current;FogVoteView*f;U result,name,w;
 if(!d)return 0;
 result=((M2)(d->image+0x2b7486))(self,0,child,context);
 f=&d->fogVoteView;f->panel=self;f->close=child;f->button=0;f->textSignature=f->staticLabels=0;
 if(child)fog_bind_button(child,f->closeVtable,0);
 f->title=fog_attach_label(d,self,L"PawFogVoteTitle");
 f->count=fog_attach_label(d,self,L"PawFogVoteCount");
 f->description=fog_attach_label(d,self,L"PawFogVoteDescription");
 f->label=fog_widget_label(d,L"Client");
 if(!f->label)return result;
 name=str(d,(const W*)L"PawFogVoteToggle");
 if(!name)return result;
 w=((C5)(d->image+0x2b88c0))((U)&name,1,0,0,f->label);release(d,name);
 if(w){
  fog_bind_button(w,f->voteVtable,1);f->button=w;
  ((M2)(d->image+0x2b7486))(self,0,w,0);
 }
 return result;
}
