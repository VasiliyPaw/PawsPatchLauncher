"""Remove the inherited kingdom-point charge from the six foundation companies."""

import json
from pathlib import Path
import re
import sys
import zipfile


WORK=Path(__file__).resolve().parent
WS=WORK.parents[1]
OUT=WS/'outputs/arcane-foundation-builders-20261207'
PRIOR=WS/'outputs/arcane-beta13-release-20261207'
sys.path.insert(0,str(WS/'work/arcane-beta10-release-20261206'))
from release10 import digest, encode, physical, read, sha, validate, write


COMPANIES={
    'drauga':('aw_kingdom_laborers','company_kingdom_settler'),
    'gauri':('aw_kingdom_builders','company_kingdom_builders'),
    'haroun':('aw_kingdom_builders','company_kingdom_tree_of_life'),
    'human':('aw_kingdom_builders','company_kingdom_human'),
    'shadow':('aw_kingdom_slavery_ground','horde_kingdom_nightbringer'),
    'undead':('aw_kingdom_boneweaver','company_kingdom_boneweaver'),
}
TEMPLATE='data/templates/template_organization_k2.tgi'
VERSION='0.6.0-beta.13-foundation-builders.test.1'
MODULE='arcane-foundation-builders'


def zero_upkeep(raw,race,actor):
    head=re.compile(rb'(?mi)^\[Thing[ \t]+Template[ \t]*=[ \t]*K2'+race.encode()+
                    rb'KingdomCompany02\][ \t\r\n]*\{[ \t\r\n]*IDS[ \t]*=[ \t]*'+actor.encode()+rb'\b')
    matches=list(head.finditer(raw))
    assert len(matches)==1,actor
    start=matches[0].start()
    end=start+re.search(rb'(?m)^\}',raw[start:]).start()
    company=raw[start:end]
    assert not re.search(rb'(?i)kingdom_points_consumed',company)
    cost=list(re.finditer(rb'(?mi)^[ \t]*\[Cost\][ \t\r\n]+[ \t]*gold[ \t]*=[ \t]*100\b',company))
    upkeep=list(re.finditer(rb'(?mi)^([ \t]*\[Upkeep\][ \t]*(\r*\n))([ \t]*)stone[ \t]*=[ \t]*6\b',company))
    assert len(cost)==len(upkeep)==1,actor
    row=upkeep[0]
    at=start+row.end(1)
    line=row[3]+b'Kingdom_points_consumed = 0'+row[2]
    return raw[:at]+line+raw[at:],at,line


def build():
    OUT.mkdir(exist_ok=True)
    physical(OUT)
    publication=read(PRIOR/'publication-final.json')
    assert publication['passed']
    core=next(row for row in publication['packages'] if row['id']=='pawpatch-core')
    core_file=PRIOR/'assets'/Path(core['urls'][0]).name
    assert core['version']=='0.6.0-beta.13' and sha(core_file)==core['sha256']
    changes=[]
    payload={}
    with zipfile.ZipFile(core_file) as archive:
        manifest={row['path']:row for row in json.loads(archive.read('module.json'))['files']}
        templates=archive.read('payload/'+TEMPLATE)
        base=re.search(rb'(?mis)^\[template K2KingdomCompany02\b.*?^\}',templates)
        assert base and re.search(rb'(?i)\[Upkeep\]\s*Kingdom_points_consumed\s*=\s*2\b',base[0])
        for race,(file,actor) in COMPANIES.items():
            path=f'data/units/{race}/{file}.tgi'
            raw=archive.read('payload/'+path)
            assert digest(raw)==manifest[path]['sha256'].upper(),path
            assert re.search(rb'(?mi)^\[template K2'+race.encode()+rb'KingdomCompany02\s+template\s*=\s*K2KingdomCompany02\]',templates),race
            patched,at,line=zero_upkeep(raw,race,actor)
            assert patched[:at]+patched[at+len(line):]==raw
            payload[path]=patched
            changes.append(dict(path=path,actor=actor,race=race,before=2,after=0,gold=100,stone=6,
                                originalSha256=digest(raw),sha256=digest(patched)))
            target=OUT/'overlay'/path
            target.parent.mkdir(parents=True,exist_ok=True)
            target.write_bytes(patched)
    archive_path=OUT/f'{MODULE}-{VERSION}.zip'
    files=[dict(path=path,size=len(raw),sha256=digest(raw)) for path,raw in payload.items()]
    with zipfile.ZipFile(archive_path,'w',zipfile.ZIP_DEFLATED) as archive:
        archive.writestr('module.json',encode(dict(id=MODULE,version=VERSION,files=files,remove=[])))
        for path,raw in payload.items():
            archive.writestr('payload/'+path,raw)
    package=dict(id=MODULE,version=VERSION,sha256=sha(archive_path),size=archive_path.stat().st_size,
                 priority=1200,required=False,experimental=True,dependsOn=['pawpatch-core'],mods=['arcane-wars'])
    assert validate(archive_path,package)==len(COMPANIES)
    write(OUT/'verification.json',dict(passed=True,testOnly=True,baseVersion=core['version'],baseSha256=core['sha256'],
          core=str(core_file),archive=str(archive_path),package=package,changes=changes))
    print('FOUNDATION_BUILDERS_PASS',len(changes),archive_path,flush=True)


if __name__=='__main__':
    build()
