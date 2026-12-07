/* Votes are ordinary ownership-checked native orders on the shared match stream.
 * The native visibility switch is written only on a unanimous accepted round. */
#define FOG_MAGIC 0x46470000u
#define FOG_ROUND_MASK 0x3fffu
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
static U fog_all(U count){return count==32?~0u:(1u<<count)-1;}
static U fog_next_round(U n){return n==FOG_ROUND_MASK?1:n+1;}
static void fog_reset(Roads*d,U world,float now){
 FogVote*v=&d->fogVote;U i;
 if(v->state==FOG_APPROVED){U flag=fog_switch(d);if(flag)B(flag,0)=(unsigned char)v->previousFog;}
 for(i=0;i<sizeof(*v)/4;i++)P(v,i*4)=0;
 v->world=world;v->lastTime=now;d->fogVoteView.textSignature=0;
}
static void fog_update(Roads*d,U world,float now,U checkRoster){
 FogVote*v=&d->fogVote;
 if(v->world!=world||now<v->lastTime)fog_reset(d,world,now);
 v->lastTime=now;
 if(v->state!=FOG_OPEN)return;
 if(now>=v->deadline){v->state=FOG_EXPIRED;return;}
 if(checkRoster){U ids[FOG_LIMIT],n=fog_roster(d,ids),i;
  if(n!=v->eligible){v->state=FOG_ROSTER_CHANGED;return;}
  for(i=0;i<n;i++)if(ids[i]!=v->ids[i]){v->state=FOG_ROSTER_CHANGED;return;}
 }
}
static void fog_notice(Roads*d);
static void fog_vote_tick(Roads*d,U world){
 float now=world?F(world,0xe8):0;U tick=world?P(world,0xe4):0;
 if(finite(now))fog_update(d,world,now,(tick&15)==0);
 if(world)fog_notice(d);
}
static U fog_accept(Roads*d,U voter,U action,U round){
 U world=P(d->image,0x5f3fb8),flag=fog_switch(d),ids[FOG_LIMIT],n,i,bit;
 FogVote*v=&d->fogVote;float now;
 if(!allowed(d)||!world||!flag||!voter)return 0;
 now=F(world,0xe8);if(!finite(now))return 0;
 fog_update(d,world,now,1);
 if(v->state==FOG_APPROVED||B(flag,0))return 0;
 if(action==FOG_START){
  if(v->state==FOG_OPEN||now<v->nextStart||round!=fog_next_round(v->round))return 0;
  n=fog_roster(d,ids);for(i=0;i<n&&ids[i]!=voter;i++);if(i==n)return 0;
  v->round=round;v->nextStart=now+120;v->deadline=now+60;v->eligible=n;
  for(bit=0;bit<n;bit++)v->ids[bit]=ids[bit];
  v->yes=1u<<i;v->state=FOG_OPEN;
 }else{
  if(v->state!=FOG_OPEN||round!=v->round||(action!=FOG_YES&&action!=FOG_NO))return 0;
  for(i=0;i<v->eligible&&v->ids[i]!=voter;i++);if(i==v->eligible)return 0;
  bit=1u<<i;if(v->yes&bit)return 0;
  if(action==FOG_NO){v->state=FOG_REJECTED;return 1;}
  v->yes|=bit;
 }
 if(v->yes==fog_all(v->eligible)){
  v->previousFog=B(flag,0);B(flag,0)=1;v->state=FOG_APPROVED;
 }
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
 FogVote*v=&d->fogVote;U world=P(d->image,0x5f3fb8),k=local(d),id,round,node,i,build=0,key,flag=fog_switch(d);
 float now;
 if(!allowed(d)||!world||!k||!flag||B(flag,0)||!(id=P(k,0x14)))return 0;
 now=F(world,0xe8);if(!finite(now))return 0;fog_update(d,world,now,1);
 if(action==FOG_START){if(v->state==FOG_OPEN||now<v->nextStart)return 0;round=fog_next_round(v->round);}
 else {if(v->state!=FOG_OPEN)return 0;round=v->round;
  for(i=0;i<v->eligible&&v->ids[i]!=id;i++);if(i==v->eligible||(v->yes&(1u<<i)))return 0;}
 if(!bridge_networked(d))return fog_accept(d,id,action,round);
 key=FOG_MAGIC|(round<<2)|action;
 for(node=P(world,8),i=0;node&&i++<65536;node=P(node,8)){
  U a=P(node,0);if(!a||P(a,0xe8)!=k||actor(d,P(a,0x14))!=a||(P(a,8)&3))continue;
  if(P(a,0x7c)){if(fog_send_with(d,a,key,FOG_COMPANY_CARRIER))return 1;}
  else if(P(a,0x98)&&!build)build=a;
 }
 /* A newly founded settlement accepts the normal set-rally-point order.
  * Consume the tagged order before it can modify that point. */
 return build?fog_send_with(d,build,key,FOG_CITY_CARRIER):0;
}
EXPORT U fog_vote_layout[]={offsetof(Roads,fogVote),sizeof(FogVote),offsetof(FogVote,ids),offsetof(FogVote,nextStart)};
EXPORT U fog_vote_check(Roads*d,U voter,U action,U round){return fog_accept(d,voter,action,round);}
EXPORT U fog_vote_input(Roads*d,U action){return action>=FOG_START&&action<=FOG_NO?fog_send(d,action):0;}

#include "fog_vote_view.h"
