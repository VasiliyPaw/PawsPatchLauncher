"""Exercise the installed factory trampoline and saved-actor cleanup policy."""

import json
from pathlib import Path
import struct
import sys

from unicorn import UC_HOOK_CODE
from unicorn.x86_const import (UC_X86_REG_EAX, UC_X86_REG_EBP, UC_X86_REG_EBX,
                              UC_X86_REG_ECX, UC_X86_REG_EDI, UC_X86_REG_ESI,
                              UC_X86_REG_ESP, UC_X86_REG_EIP)


WORK = Path(__file__).resolve().parent
fixture_path = WORK/'test_ai.py'
scope = {'__file__':str(fixture_path), '__name__':'bridge_fixture'}
exec(compile(fixture_path.read_text('utf-8').split('\nfor image,cave in ')[0],str(fixture_path),'exec'),scope)
out = scope['args'].out
fixture = scope['Fixture']
manifest = scope['m']
save_report = json.loads((out/'saves.json').read_text('utf-8'))
factory = 0x242ba3
abort = 0x242eb6
hook = next(h for h in manifest['hooks'] if h['site']==factory)
assert save_report['passed'] and hook['before'] == '8b470433f6'
checks = []


def check(label, actual, expected):
    assert actual == expected, (label,actual,expected)
    checks.append(label)


def test(image, cave):
    f = fixture(image,cave)
    u = f.u
    native_removals = []
    context = 0x20780000
    stack = 0x3000f000
    registers = {UC_X86_REG_EBX:f.world,UC_X86_REG_EDI:context,UC_X86_REG_ECX:0x20350000,
                 UC_X86_REG_EBP:0x30010000,UC_X86_REG_ESI:0x20351000,UC_X86_REG_ESP:stack}
    u.mem_write(image+factory,b'\xe8'+struct.pack('<i',cave+hook['entry']-(image+factory+5)))

    def stop(uc, address, size, data):
        uc.emu_stop()

    def remove(uc, address, size, data):
        esp = u.reg_read(UC_X86_REG_ESP)
        target = f.r(esp+4)
        native_removals.append((u.reg_read(UC_X86_REG_ECX),target))
        f.w(target+8,f.r(target+8)|2)
        u.reg_write(UC_X86_REG_EAX,0)
        u.reg_write(UC_X86_REG_ESP,esp+8)
        u.reg_write(UC_X86_REG_EIP,f.r(esp))

    for rva in (factory+5,abort):
        u.hook_add(UC_HOOK_CODE,stop,begin=image+rva,end=image+rva)
    u.hook_add(UC_HOOK_CODE,remove,begin=image+0x24338e,end=image+0x24338e)

    def at_factory(definition, expected, label, world=None):
        definition_address = f.definition(definition)
        f.w(context+4,definition_address)
        for reg,value in registers.items():
            u.reg_write(reg,value if reg!=UC_X86_REG_EBX or world is None else world)
        u.emu_start(image+factory,0,count=48000)
        check(label+' branch',u.reg_read(UC_X86_REG_EIP),image+expected)
        check(label+' frame stack',u.reg_read(UC_X86_REG_ESP),stack)
        check(label+' native context',u.reg_read(UC_X86_REG_EDI),context)
        check(label+' displaced instructions',(u.reg_read(UC_X86_REG_EAX),u.reg_read(UC_X86_REG_ESI)),(definition_address,0))

    f.w(image+0x5f3fec,0x20790000)
    f.w(0x20790000+0x2e4,0x20790018)  # non-host still enforces simulation-side placement
    f.w(f.session+0x100,1)
    for snapshot in save_report['saves']:
        for entry in snapshot['bridges']:
            name = entry['definition']
            f.make_actor(f.danger,300,f.kingdom,*entry['xyz'][:2])
            f.w(f.danger+4,f.definition(name))
            f.w(f.danger+8,0)
            label = f'{image:x}/{snapshot["copy"]}/{entry["id"]}'
            at_factory(name,abort if entry['prototype'] else factory+5,label)
            before = len(native_removals)
            removed = f.call('bridge_retire_menu_actor',[f.state,f.danger])
            check(label+' retirement',removed,int(entry['prototype']))
            check(label+' native removal count',len(native_removals)-before,int(entry['prototype']))
            if entry['prototype']:
                check(label+' native removal receiver',native_removals[-1],(f.world,f.danger))
                check(label+' idempotent retirement',f.call('bridge_retire_menu_actor',[f.state,f.danger]),0)

    at_factory('human_outpost',factory+5,'ordinary structure')
    at_factory('paws_bridge_drauga_stone_x_20',factory+5,'validated bridge actor')
    at_factory('paws_bridge_shadow_wood_site',factory+5,'different not-yet-active world',f.world+0x8000)
    f.w(image+0x5f9218,1)
    at_factory('paws_bridge_shadow_wood_site',factory+5,'save actors readable while staging')
    f.w(f.danger+4,f.definition('paws_bridge_shadow_wood_site'))
    f.w(context+4,f.definition('paws_bridge_shadow_wood_site'))
    for export,args in (('bridge_builder_spawn',[context]),('bridge_builder_spawn_alternate',[context]),
                        ('bridge_construct_request',[f.definition('paws_bridge_shadow_wood_site'),f.kingdom,1,1,1])):
        check(export+' protects explicit creation during mode change',f.call(export,args,selfptr=f.world),0)


for addresses in ((0x460000,0x10000000),(0x210000,0x1600000)):
    test(*addresses)

(out/'factory-test.json').write_text(json.dumps(dict(passed=True,checks=len(checks),
    checkedSaveSnapshots=len(save_report['saves']),relocationBases=2,liveGame=False),indent=2)+'\n','utf-8')
print('FACTORY PLACEMENT PASS',len(checks),flush=True)
