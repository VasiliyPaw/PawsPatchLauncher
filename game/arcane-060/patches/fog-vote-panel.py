"""The F5 panel and its six launcher-language translations."""

import re


STRINGS = (
    ('Reveal the map', 'The map is revealed when all players vote in favour.',
     'Votes in favour  ', 'Vote to reveal', 'Withdraw your vote', 'Fog of war is off', 'Map revealed'),
    ('Раскрытие карты', 'Карта откроется, когда все игроки проголосуют за.',
     'Голосов за  ', 'Голосовать за', 'Отозвать голос', 'Туман войны снят', 'Карта раскрыта'),
    ('Karte aufdecken', 'Die Karte wird aufgedeckt, wenn alle Spieler zustimmen.',
     'Ja-Stimmen  ', 'Für Aufdeckung stimmen', 'Stimme zurückziehen', 'Kriegsnebel aufgehoben', 'Karte aufgedeckt'),
    ('Révéler la carte', 'La carte se révèle lorsque tous les joueurs votent pour.',
     'Votes pour  ', 'Voter pour', 'Retirer mon vote', 'Brouillard de guerre levé', 'Carte révélée'),
    ('Odhalení mapy', 'Mapa se odhalí, jakmile budou všichni hráči hlasovat pro.',
     'Hlasy pro  ', 'Hlasovat pro', 'Odvolat hlas', 'Válečná mlha vypnuta', 'Mapa odhalena'),
    ('Відкриття карти', 'Карта відкриється, коли всі гравці проголосують за.',
     'Голосів за  ', 'Голосувати за', 'Відкликати голос', 'Туман війни знято', 'Карту відкрито'),
)
NOTICES = (
    (' voted to reveal the map. Press F5 to vote.', ' withdrew their vote to reveal the map.',
     'All players voted in favour. The map is revealed.', 'A player'),
    (' голосует за раскрытие карты. Голосование в F5.', ' отзывает голос за раскрытие карты.',
     'Все игроки проголосовали за. Карта раскрыта.', 'Игрок'),
    (' stimmt für die Aufdeckung der Karte. Mit F5 abstimmen.', ' zieht die Stimme zur Kartenaufdeckung zurück.',
     'Alle Spieler haben zugestimmt. Die Karte ist aufgedeckt.', 'Jemand'),
    (' vote pour révéler la carte. Appuyez sur F5 pour voter.', ' retire son vote pour révéler la carte.',
     'Tous les joueurs ont voté pour. La carte est révélée.', 'Un joueur'),
    (' hlasuje pro odhalení mapy. Hlasujte klávesou F5.', ' odvolává hlas pro odhalení mapy.',
     'Všichni hráči hlasovali pro. Mapa je odhalena.', 'Hráč'),
    (' голосує за відкриття карти. Голосування у F5.', ' відкликає голос за відкриття карти.',
     'Усі гравці проголосували за. Карту відкрито.', 'Гравець'),
)


def header():
    def table(name, rows):
        assert all(len(row) == len(rows[0]) for row in rows)
        def wide(value):
            return 'L"' + ''.join('\\x%04x' % ord(c) for c in value) + '"'
        body = ',\n'.join('{' + ','.join(map(wide, row)) + '}' for row in rows)
        return f'static const wchar_t* {name}[{len(rows)}][{len(rows[0])}]={{\n{body}\n}};\n'
    return table('fog_labels', STRINGS) + table('fog_notices', NOTICES)


def label(name, top, height, size, inset, color, multiline=False):
    return f'''[{name} Template=LabelWidget]
{{
 [View Template=NoVE]
 {{
  L = {inset}
  T = {top}
  R = {inset}r
  B = +{height}
 }}
 [Label Template=Shared{size}CenteredLabelVE]
 {{
  text = ""
  color = {color}
  multiline = {str(multiline).lower()}
 }}
}}
'''


def objectives(raw):
    encoding = 'utf-16' if raw.startswith((b'\xff\xfe', b'\xfe\xff')) else 'ascii'
    text = raw.decode(encoding).replace('\r\r\n', '\n').replace('\r\n', '\n')
    text, count = re.subn(
        r'\[Child Template=SharedSmall(?:Centered|Left)LabelVE\]\s*\{[^{}]*'
        r'text = "#objectives_display_Child_text(?:_\d+)?"\s*\}', '', text)
    assert count == 3
    text, count = re.subn(
        r'(?m)^\s*L = 18\n\s*T = (?:51|310)\n\s*R = 18r',
        '\n            L = -4000\n            T = -4000\n            R = +240', text)
    assert count == 2
    text, count = re.subn(r'(\[View\]\s*\{)', r'\1\n\t\tB = +204', text, count=1)
    assert count == 1
    controls = '''[ButtonClose]
{
 [View]
 {
  L = 41r
  T = 12
  R = +25
  B = +25
 }
}
'''
    controls += label('PawFogVoteTitle', 15, 29, 'Medium', 58, '1,.88,.60')
    controls += label('PawFogVoteCount', 58, 25, 'Medium', 24, '1,.88,.60')
    controls += label('PawFogVoteDescription', 91, 39, 'Small', 28, '.85,.88,.93', True)
    client = label('Client', 8, 24, 'Small', 4, '1,1,1')
    controls += f'''[PawFogVoteToggle Template=SharedPushButtonWidgetBase]
{{
 [View]
 {{
  L = 20%
  T = 140
  R = 80%
  B = +42
 }}
{client}
}}
'''
    parent = text.rstrip()
    assert parent.endswith('\n}')
    nested = ''.join('\t' + line + '\n' for line in controls.splitlines())
    return (parent[:-1] + nested + '}\n').encode('utf-16')
