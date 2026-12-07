/* The authenticated native order stream carries each player's current vote. */
#define FOG_MAGIC 0x46560000u
#define FOG_LEGACY_MAGIC 0x46470000u
enum { FOG_COMPANY_CARRIER=5, FOG_CITY_CARRIER=16 };

static U fog_switch(Roads*d){U config=P(d->image,0x5f95f0);return config?P(config,0x1bc):0;}
static U fog_roster(Roads*d,U*ids){
 U session=P(d->image,0x5f3fe4),node=session?P(session,0xc8):0,n=0,steps=0;
 for(;node&&steps++<96;node=P(node,4)){
  U player=P(node,0),kingdom,id,i,j;
  if(!player||B(player,0xc)||!(kingdom=P(player,0x28))||!(id=P(kingdom,0x14)))continue;
  for(i=0;i<n&&ids[i]<id;i++);
  if(i<n&&ids[i]==id)continue;
  if(n==FOG_LIMIT)return 0;
  for(j=n;j>i;j--)ids[j]=ids[j-1];ids[i]=id;n++;
 }
 if(!n&&!bridge_networked(d)){
  U k=local(d);if(k&&P(k,0x14))ids[n++]=P(k,0x14);
 }
 return node?0:n;
}
static U fog_member(const FogVote*v,U id){
 U i;for(i=0;i<v->eligible;i++)if(v->ids[i]==id)return 1u<<i;
 return 0;
}
static void fog_reset(Roads*d,U world,float now){
 FogVote*v=&d->fogVote;U i;
 if(v->state==FOG_REVEALED){U flag=fog_switch(d);if(flag)B(flag,0)=0;}
 for(i=0;i<sizeof(*v)/4;i++)P(v,i*4)=0;
 v->world=world;v->lastTime=now;d->fogVoteView.textSignature=0;
}
static void fog_update(Roads*d,U world,float now,U checkRoster){
 FogVote*v=&d->fogVote;U ids[FOG_LIMIT],n,i,changed;
 if(v->world!=world||now<v->lastTime)fog_reset(d,world,now);
 v->lastTime=now;
 if(!world||!checkRoster||v->state==FOG_REVEALED)return;
 n=fog_roster(d,ids);changed=n!=v->eligible;
 for(i=0;i<n;i++)if(ids[i]!=v->ids[i])changed=1;
 if(!changed)return;
 /* A new group needs a fresh set of votes. A departure never reveals the map. */
 v->eligible=n;v->yes=0;v->state=n?FOG_OPEN:0;
 for(i=0;i<n;i++)v->ids[i]=ids[i];
}
static void fog_vote_tick(Roads*d,U world){
 float now=world?F(world,0xe8):0;U tick=world?P(world,0xe4):0;
 if(finite(now))fog_update(d,world,now,(tick&15)==0||d->fogVote.world!=world);
}
static void fog_notice(Roads*d,U kingdom,U action);
static U fog_accept(Roads*d,U kingdom,U action){
 U world=P(d->image,0x5f3fb8),flag=fog_switch(d),bit,all;
 FogVote*v=&d->fogVote;float now;
 if(!allowed(d)||!world||!flag||!kingdom||(action!=FOG_YES&&action!=FOG_WITHDRAW))return 0;
 now=F(world,0xe8);if(!finite(now))return 0;fog_update(d,world,now,1);
 if(v->state!=FOG_OPEN||B(flag,0)||!(bit=fog_member(v,P(kingdom,0x14))))return 0;
 if((!!(v->yes&bit))==(action==FOG_YES))return 0;
 if(action==FOG_YES)v->yes|=bit;else v->yes&=~bit;
 v->revision++;
 fog_notice(d,kingdom,action);
 all=v->eligible==32?~0u:(1u<<v->eligible)-1;
 if(v->yes==all){B(flag,0)=1;v->state=FOG_REVEALED;fog_notice(d,0,0);}
 return 1;
}
static U fog_send_with(Roads*d,U a,U key,U kind){
 U c=((U(*)(U))(d->image+0x2ef03c))(0x40),held,ok;
 if(!c)return 0;held=m1(d,0x22f4e9,c,kind);if(!held)return 0;P(held,4)++;
 P(held,0xc)|=BRIDGE_NET_TAG|4|0x10;P(held,0x28)=key;
 F(held,0x18)=F(a,0x20);F(held,0x1c)=F(a,0x24);
 ok=bridge_net_submit(d,a,held);m0(d,0x42fca,(U)&held);return ok;
}
static U fog_send(Roads*d,U action){
 FogVote*v=&d->fogVote;U world=P(d->image,0x5f3fb8),k=local(d),id,node,i,build=0,key,flag=fog_switch(d),bit;
 if(!allowed(d)||!world||!k||!flag||B(flag,0)||!(id=P(k,0x14)))return 0;
 if(!action)action=(v->yes&fog_member(v,id))?FOG_WITHDRAW:FOG_YES;
 if(!bridge_networked(d))return fog_accept(d,k,action);
 bit=fog_member(v,id);
 if(!bit||(!!(v->yes&bit))==(action==FOG_YES))return 0;
 key=FOG_MAGIC|action;
 for(node=P(world,8),i=0;node&&i++<65536;node=P(node,8)){
  U a=P(node,0);if(!a||P(a,0xe8)!=k||actor(d,P(a,0x14))!=a||(P(a,8)&3))continue;
  if(P(a,0x7c)){if(fog_send_with(d,a,key,FOG_COMPANY_CARRIER))return 1;}
  else if(P(a,0x98)&&!build)build=a;
 }
 /* The settlement carrier allows voting before a player recruits a company. */
 return build?fog_send_with(d,build,key,FOG_CITY_CARRIER):0;
}
EXPORT const U fog_vote_layout[]={offsetof(Roads,fogVote),sizeof(FogVote),offsetof(FogVote,ids),offsetof(FogVote,lastTime)};
EXPORT U fog_vote_input(Roads*d,U action){return action<=FOG_WITHDRAW?fog_send(d,action):0;}

#include "fog_vote_view.h"
