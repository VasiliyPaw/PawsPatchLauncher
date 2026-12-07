"""Remove only startup-video declarations; preserve version and all other bytes."""
import argparse,hashlib,json,re
from pathlib import Path

def transform(raw):
    encoding='utf-16' if raw.startswith((b'\xff\xfe',b'\xfe\xff')) else 'utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'
    try:text=raw.decode(encoding)
    except UnicodeDecodeError:encoding='cp1251';text=raw.decode(encoding)
    pattern=re.compile(r'^\s*string\s+IntroVideo([1-9][0-9]*)\s*=',re.I)
    kept=[];removed=[]
    for line in text.splitlines(keepends=True):
        match=pattern.match(line)
        if match:removed.append(dict(index=int(match[1]),line=line.rstrip('\r\n')))
        else:kept.append(line)
    output=''.join(kept).encode(encoding)
    # Preserve endian BOM even on an input that differs from this Windows host.
    if raw.startswith(b'\xfe\xff'):output=b'\xfe\xff'+''.join(kept).encode('utf-16-be')
    assert transform_once_no_intro(output)
    return output,removed

def transform_once_no_intro(raw):
    enc='utf-16' if raw.startswith((b'\xff\xfe',b'\xfe\xff')) else 'utf-8-sig'
    try:text=raw.decode(enc)
    except UnicodeDecodeError:text=raw.decode('cp1251')
    return not re.search(r'^\s*string\s+IntroVideo[1-9][0-9]*\s*=',text,re.M|re.I)

def main():
    p=argparse.ArgumentParser();p.add_argument('source',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
    source=a.source.resolve();target=a.output.resolve()
    assert str(target).lower().startswith('g:'),'Project outputs must stay on G:'
    assert source!=target,'Never overwrite the source'
    assert not target.exists(),'Refusing to overwrite previous evidence'
    raw=source.read_bytes();new,removed=transform(raw);target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(new)
    report=dict(source=str(source),sourceSha256=hashlib.sha256(raw).hexdigest(),output=str(target),sha256=hashlib.sha256(new).hexdigest(),removed=removed,onlyIntroDeclarationsRemoved=True)
    target.with_suffix('.change.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8');print(json.dumps(report,ensure_ascii=False))
if __name__=='__main__':main()
