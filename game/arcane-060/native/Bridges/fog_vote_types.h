enum { FOG_START=1, FOG_YES, FOG_NO, FOG_LIMIT=32 };
enum { FOG_IDLE, FOG_OPEN, FOG_REJECTED, FOG_EXPIRED, FOG_ROSTER_CHANGED, FOG_APPROVED };

typedef struct {
 U world,round,state,eligible,yes,ids[FOG_LIMIT],noticeState,previousFog;
 float nextStart,deadline,lastTime;
} FogVote;

typedef struct {
 U panel,title,status,labels[3],buttons[3],vtable[54],initializedLabels,textSignature;
} FogVoteView;
