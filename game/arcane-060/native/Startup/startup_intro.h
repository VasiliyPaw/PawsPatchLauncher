/* Keep the stock transition to the menu and leave its intro queue empty. */
static int skip_intro_queue(void){
 const uint32_t site=0x2bb7c5,end=0x2bb876;
 static const unsigned char expected[]={0x6a,0x02,0xe8,0x5d,0x2d,0x04,0x00};
 static const unsigned char finish[]={0x8b,0x4d,0xf4,0x5f,0x5e,0x5b,0x64,0x89,0x0d,0x00,0x00,0x00,0x00,0xc9,0xc2,0x04,0x00};
 unsigned char patch[]={0xe9,0,0,0,0,0x90,0x90};
 uint32_t relative=end-site-5;
 DWORD old,ignored;
 void* entry=(void*)(base+site);
 if(memcmp(entry,expected,sizeof(expected))||memcmp((void*)(base+end),finish,sizeof(finish)))return 0;
 if(!VirtualProtect(entry,sizeof(patch),PAGE_EXECUTE_READWRITE,&old))return 0;
 memcpy(patch+1,&relative,sizeof(relative));
 memcpy(entry,patch,sizeof(patch));
 if(!VirtualProtect(entry,sizeof(patch),old,&ignored))return 0;
 return FlushInstructionCache(GetCurrentProcess(),entry,sizeof(patch))!=0;
}
