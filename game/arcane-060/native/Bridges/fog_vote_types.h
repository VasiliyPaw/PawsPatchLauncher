enum { FOG_YES=1, FOG_WITHDRAW, FOG_LIMIT=32 };
enum { FOG_OPEN=1, FOG_REVEALED=5 };

typedef struct {
 U world,revision,state,eligible,yes,ids[FOG_LIMIT];
 float lastTime;
} FogVote;

typedef struct {
 U panel,title,count,description,button,label,close;
 U voteVtable[54],closeVtable[54];
 U staticLabels,textSignature;
} FogVoteView;
