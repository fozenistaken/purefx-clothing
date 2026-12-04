"""Builds resource/purefx_wardrobe/html/pf-icons.js, the one icon sprite of every PureFX page and the app.

One name per meaning: pf-<name>. Phosphor Regular (MIT) first; Hugeicons and IconOven stroke-rounded at stroke 1.5
(both MIT) only where Phosphor has no icon. Icons come from the Iconify API; run with network:
    python tools/icons.py
"""
import json
import os
import urllib.request

ICONS = [
    ('tops', 'ph', 't-shirt'), ('legs', 'ph', 'pants'), ('shoes', 'ph', 'sneaker'), ('hats', 'ph', 'baseball-cap'),
    ('glasses', 'ph', 'sunglasses'), ('watches', 'ph', 'watch'), ('bags', 'ph', 'backpack'), ('masks', 'ph', 'mask-happy'),
    ('decals', 'ph', 'shield-star'), ('gear', 'ph', 'belt'), ('none', 'ph', 'prohibit'), ('gloves', 'hugeicons', 'glove'),
    ('ears', 'iconoven', 'earring'), ('chains', 'iconoven', 'necklace'), ('vests', 'hugeicons', 'bulletproof-vest'),
    ('bracelets', 'iconoven', 'bracelet'),
    ('close', 'ph', 'x'), ('check', 'ph', 'check'), ('plus', 'ph', 'plus'), ('minus', 'ph', 'minus'),
    ('undo', 'ph', 'arrow-u-up-left'), ('redo', 'ph', 'arrow-u-up-right'), ('search', 'ph', 'magnifying-glass'),
    ('edit', 'ph', 'pencil-simple'), ('delete', 'ph', 'trash'), ('copy', 'ph', 'copy'), ('download', 'ph', 'download-simple'),
    ('export', 'ph', 'export'), ('open', 'ph', 'arrow-square-out'), ('play', 'ph', 'play'), ('pause', 'ph', 'pause'),
    ('random', 'ph', 'shuffle'), ('reset', 'ph', 'arrows-counter-clockwise'), ('sort', 'ph', 'sort-ascending'),
    ('view', 'ph', 'eye'), ('grip', 'ph', 'dots-six-vertical'),
    ('left', 'ph', 'caret-left'), ('right', 'ph', 'caret-right'), ('up', 'ph', 'caret-up'), ('down', 'ph', 'caret-down'),
    ('back', 'ph', 'arrow-left'), ('next', 'ph', 'arrow-right'), ('turn-left', 'ph', 'arrow-counter-clockwise'),
    ('turn-right', 'ph', 'arrow-clockwise'), ('drag', 'ph', 'hand-grabbing'),
    ('cash', 'ph', 'money'), ('bank', 'ph', 'bank'), ('item', 'ph', 'package'), ('basket', 'ph', 'shopping-bag'),
    ('tag', 'ph', 'tag'), ('hanger', 'ph', 'coat-hanger'), ('face', 'ph', 'smiley'), ('body', 'ph', 'person'),
    ('store', 'ph', 'storefront'), ('place', 'ph', 'map-pin'), ('door', 'ph', 'door'), ('job', 'ph', 'identification-card'),
    ('people', 'ph', 'users'), ('parents', 'ph', 'users-three'), ('log', 'ph', 'list'), ('status', 'ph', 'pulse'),
    ('here', 'ph', 'crosshair'), ('sale', 'ph', 'percent'), ('rules', 'ph', 'sliders'), ('grid', 'ph', 'squares-four'),
    ('folder', 'ph', 'folder'), ('analyse', 'ph', 'scan'), ('optimise', 'ph', 'gauge'), ('merge', 'ph', 'git-merge'),
    ('fit', 'ph', 'ruler'), ('pictures', 'ph', 'image'), ('flag', 'ph', 'flag'), ('problems', 'ph', 'list-checks'),
    ('about', 'ph', 'info'), ('settings', 'ph', 'gear'), ('window', 'ph', 'square'), ('windows', 'ph', 'browsers'),
    ('file', 'ph', 'file-code'), ('compare', 'ph', 'split-horizontal'), ('discord', 'ph', 'discord-logo'), ('web', 'ph', 'globe'),
    ('barber', 'ph', 'scissors'), ('tattoo', 'ph', 'needle'), ('surgeon', 'ph', 'syringe'), ('makeup', 'ph', 'paint-brush'),
    ('colour', 'ph', 'drop'), ('hide-hair', 'ph', 'eye-closed'), ('character', 'ph', 'user-circle'), ('heal', 'ph', 'first-aid'),
]
FAVOURITE = ('ph', 'heart', 'heart-fill')
HTML = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'resource', 'purefx_wardrobe', 'html')
OUT, NOTICE = os.path.join(HTML, 'pf-icons.js'), os.path.join(HTML, 'ICONS.txt')
SETS = {'ph': 'Phosphor Icons (https://phosphoricons.com)', 'hugeicons': 'Hugeicons free (https://hugeicons.com)',
        'iconoven': 'IconOven (https://iconoven.com)'}


def fetch(prefix, names):
    url = f'https://api.iconify.design/{prefix}.json?icons=' + ','.join(sorted(set(names)))
    req = urllib.request.Request(url, headers={'User-Agent': 'purefx-icons'})
    data = json.load(urllib.request.urlopen(req, timeout=30))
    missing = data.get('not_found') or []
    if missing:
        raise SystemExit(f'{prefix}: not found: {missing}')
    return data['icons'], data.get('width', 24)


def main():
    sets = {}
    for _, prefix, name in ICONS + [(None, FAVOURITE[0], FAVOURITE[1]), (None, FAVOURITE[0], FAVOURITE[2])]:
        sets.setdefault(prefix, []).append(name)
    got = {p: fetch(p, n) for p, n in sets.items()}
    out = []
    for meaning, prefix, name in ICONS:
        icons, size = got[prefix]
        body = icons[name]['body']
        if prefix == 'ph':
            body = body.replace('<path fill="currentColor"', '<path fill="currentColor" stroke="none"')
        out.append(f'  <symbol id="pf-{meaning}" viewBox="0 0 {size} {size}">{body}</symbol>')
    icons, size = got['ph']
    solid = icons[FAVOURITE[2]]['body'].replace('fill="currentColor"', 'stroke="none" style="fill:var(--heart,none)"')
    line = icons[FAVOURITE[1]]['body'].replace('<path fill="currentColor"', '<path fill="currentColor" stroke="none"')
    out.append(f'  <symbol id="pf-favourite" viewBox="0 0 {size} {size}">{solid}{line}</symbol>')
    text = ("document.body.insertAdjacentHTML('afterbegin', `<svg width=\"0\" height=\"0\" style=\"position:absolute\" "
            "aria-hidden=\"true\">\n" + '\n'.join(out) + '\n</svg>`);\n')
    with open(OUT, 'w', encoding='utf8', newline='\n') as f:
        f.write(text)
    lines = ['Icons, all MIT License, taken through Iconify (https://iconify.design):']
    for prefix, names in sets.items():
        lines.append(f'{SETS[prefix]}: ' + ', '.join(sorted(set(names))))
    lines.append('Changed: Phosphor drawings get stroke="none"; the heart gets a fill that the page sets with --heart.')
    with open(NOTICE, 'w', encoding='utf8', newline='\n') as f:
        f.write('\n'.join(lines) + '\n')
    print(f'{len(out)} icons -> {os.path.normpath(OUT)}')


if __name__ == '__main__':
    main()
