"""Build the native F5 panel and the strings for the six launcher languages."""

import re
import struct
from pathlib import Path


LANGUAGES = ('en', 'ru', 'de', 'fr', 'cs', 'uk')
STRINGS = (
    ('Fog of war','Start and vote yes','Yes','No','All players must vote yes to reveal the map.',
     'Yes votes: ','Vote was rejected.','Vote expired.','Players changed. The vote was cancelled.','Fog of war is off.',
     'Seconds left: ','Next vote in seconds: '),
    ('Туман войны','Начать и голосовать за','За','Против','Чтобы открыть карту, все игроки должны проголосовать за.',
     'Голосов за: ','Предложение отклонено.','Время голосования истекло.','Состав игроков изменился. Голосование отменено.','Туман войны отключён.',
     'Осталось секунд: ','До нового голосования, сек.: '),
    ('Nebel des Krieges','Starten und zustimmen','Ja','Nein','Alle Spieler müssen der Kartenaufdeckung zustimmen.',
     'Ja-Stimmen: ','Abstimmung abgelehnt.','Abstimmung abgelaufen.','Spielerliste geändert. Abstimmung abgebrochen.','Nebel des Krieges ist aus.',
     'Verbleibende Sekunden: ','Nächste Abstimmung in Sekunden: '),
    ('Brouillard de guerre','Lancer et voter oui','Oui','Non','Tous les joueurs doivent voter oui pour révéler la carte.',
     'Votes oui : ','Proposition rejetée.','Le vote a expiré.','Les joueurs ont changé. Vote annulé.','Le brouillard de guerre est désactivé.',
     'Secondes restantes : ','Prochain vote dans (s) : '),
    ('Válečná mlha','Zahájit a hlasovat ano','Ano','Ne','Pro odkrytí mapy musí všichni hráči hlasovat ano.',
     'Hlasy pro: ','Návrh zamítnut.','Hlasování vypršelo.','Seznam hráčů se změnil. Hlasování zrušeno.','Válečná mlha je vypnutá.',
     'Zbývá sekund: ','Další hlasování za sekund: '),
    ('Туман війни','Почати й голосувати за','За','Проти','Щоб відкрити карту, усі гравці мають проголосувати за.',
     'Голосів за: ','Пропозицію відхилено.','Час голосування вичерпано.','Склад гравців змінився. Голосування скасовано.','Туман війни вимкнено.',
     'Залишилось секунд: ','До нового голосування, сек.: '),
)
START_NOTICE = (
    'Vote to disable fog of war. Press F5 to vote.',
    'Началось голосование за снятие тумана войны. Нажмите F5, чтобы проголосовать.',
    'Abstimmung über den Nebel des Krieges. Mit F5 abstimmen.',
    'Vote sur le brouillard de guerre. Appuyez sur F5 pour voter.',
    'Hlasuje se o vypnutí válečné mlhy. Hlasujte klávesou F5.',
    'Почалось голосування за зняття туману війни. Натисніть F5, щоб проголосувати.',
)


def header():
    def row(strings):
        return '{'+','.join('L"'+''.join('\\x%04x'%ord(c) for c in value)+'"' for value in strings)+'}'
    entries = ',\n'.join(map(row, STRINGS))
    notices = ',\n'.join(row((message, *words[6:10])) for message,words in zip(START_NOTICE,STRINGS))
    return 'static const wchar_t* fog_labels[6][12]={\n'+entries+'\n};\nstatic const wchar_t* fog_notices[6][5]={\n'+notices+'\n};\n'


def rwd_entry(path, name):
    with path.open('rb') as stream:
        magic,version,count = struct.unpack('<4sII',stream.read(12))
        assert (magic,version)==(b'TGCK',2) and 3<=count<=32
        stream.seek(-96*count,2)
        sections = {}
        for _ in range(count):
            row=stream.read(96)
            sections[row[:64].decode('utf-16le').split('\0')[0]]=struct.unpack_from('<QQ',row,64)
        stream.seek(sections['Footer'][0])
        entries,=struct.unpack('<I',stream.read(4))
        assert entries<100000
        for _ in range(entries):
            units,=struct.unpack('<H',stream.read(2))
            filename=stream.read(2*units).decode('utf-16le')
            offset,size,flags,_=struct.unpack('<QQII',stream.read(24))
            if filename.casefold()==name.casefold():
                assert flags==0 and 0<size<64*1024 and offset+size<=sections['Files'][1]
                stream.seek(sections['Files'][0]+offset)
                return stream.read(size)
    raise KeyError(name)


def label(name,top,height,style,inset=18):
    return f'''[{name} Template=LabelWidget]
{{
 [View Template=NoVE]
 {{
  L = {inset}
  T = {top}
  R = {inset}r
  B = +{height}
 }}
 [Label Template={style}]
 {{
  text = ""
  multiline = true
 }}
}}
'''


def button(name,left,right,top):
    client=label('Client',1,27,'SharedSmallCenteredLabelVE',1)
    return f'''[{name} Template=SharedPushButtonWidgetBase]
{{
 [View]
 {{
  L = {left}
  T = {top}
  R = {right}
  B = +30
 }}
{client}
}}
'''


def objectives(raw):
    encoding='utf-16' if raw.startswith((b'\xff\xfe',b'\xfe\xff')) else 'ascii'
    text=raw.decode(encoding).replace('\r\r\n','\n').replace('\r\n','\n')
    text,n=re.subn(r'text = "#objectives_display_Child_text(?:_\d+)?"','text = ""',text)
    assert n==3
    text,n=re.subn(r'(?m)^\s*L = 18\n\s*T = (?:51|310)\n\s*R = 18r',
        '\n            L = -4000\n            T = -4000\n            R = +240',text)
    assert n==2
    controls=label('PawFogVoteTitle',18,34,'SharedSmallCenteredLabelVE')
    controls+=label('PawFogVoteStatus',65,72,'SharedSmallCenteredLabelVE')
    controls+=button('PawFogVoteStart','18','18r',150)
    controls+=button('PawFogVoteYes','18','48%',197)
    controls+=button('PawFogVoteNo','52%','18r',197)
    parent=text.rstrip()
    assert parent.endswith('\n}')
    nested=''.join('\t'+line+'\n' for line in controls.splitlines())
    return (parent[:-1]+nested+'}\n').encode('utf-16')
