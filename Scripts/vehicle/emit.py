"""Where a generated C# table goes: compared with the repo's file, and written over it only with --write."""
import difflib, os, sys

import meshlib as ml


def finish(name, text):
    path = os.path.join(ml.MOD, name)
    new = text.replace('\r\n', '\n')
    old = open(path, encoding='utf-8-sig').read().replace('\r\n', '\n') if os.path.exists(path) else ''
    if new == old:
        print(name, 'is up to date')
        return
    if '--write' in sys.argv:
        with open(path, 'w', encoding='utf-8', newline='\r\n') as f:
            f.write(new)
        print('wrote', path)
        return
    changed = list(difflib.unified_diff(old.split('\n'), new.split('\n'), 'repo', 'generated', lineterm='', n=1))
    print(name, 'differs (%d diff lines; --write to replace it):' % len(changed))
    print('\n'.join(changed[:40]))
