/* Pure presentation helpers, shared with the translated-name regression. */
static int native_icon(wchar_t c){return c==28||c==29||(c>=128&&c<=159);}
static const wchar_t*unique_local_hint(const wchar_t*name,wchar_t names[][160],const wchar_t*const*details,unsigned count){
 unsigned i,seen=0;const wchar_t*found=L"";
 for(i=0;i<count;i++)if(name&&wcscmp(name,names[i])==0){if(seen&&wcscmp(found,details[i]))return L"";found=details[i];seen=1;}
 return found;
}
