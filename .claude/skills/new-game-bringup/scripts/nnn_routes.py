# Probe: how a SystemNNN game's routes open, from its compiled scripts (.spt), its variable names (var.fxf) and, in
# flowchart games such as EXTRAVAGANZA, its chart maps (chart/chartN.fxf). Independent of vnt's code. Dialogue is never
# read: only the control code, the symbols it names (labels, script and scene names, choice options), the variables
# and the charts' node titles.
#
# The record format is the engine's own (tinyan/SystemNNN: nnnLib/execscript.cpp, nnnUtilLib/scriptDefine.h and
# scriptcommand.h; the charts: nnnUtilLib/chartList.cpp and nnnLib/commonChartMenu.cpp; read only, nothing copied).
# dev-docs/games/mindead-blood.md describes the file; dev-docs/games/extravaganza.md the chart game.
#
# Usage:
#   python -I -X utf8 nnn_routes.py dump <game> <script> [<from> [<to>]]
#     The script's code, one record a line, variables by name. <script> is a name such as 01 (spt/01.spt); <from> and
#     <to> limit it to a range of word addresses (hex). Text, sound and picture records are left out.
#   python -I -X utf8 nnn_routes.py routes <game>
#     The route report, in Markdown: every chart node with what playing it sets, which nodes it closes or opens and
#     under which conditions; every flag with where it's set and tested; every choice and what each option does.
#
# A file's original is its .bak when there is one, as vnt reads them while a patch is installed.
import collections
import os
import re
import struct
import sys
import unicodedata

IDENTIFY = {
    0x66660001: 'data', 0x66660002: 'control', 0x66660003: 'command', 0x66660004: 'function',
    0x66660005: 'calcu', 0x66660006: 'syscommand', 0x66660007: 'sysfunction',
}
CONTROL = {
    0x55560001: 'nop', 0x55560002: 'if', 0x55560003: 'elsif', 0x55560004: 'else', 0x55560005: 'end',
    0x55560006: 'next', 0x55560007: 'return', 0x55560008: 'case', 0x55560009: 'sub', 0x5556000A: 'script',
    0x5556000B: 'exit', 0x5556000C: 'endfilm', 0x5556000D: 'startmessage', 0x5556000E: 'endkoma',
    0x55560011: 'while', 0x55560013: 'endif', 0x55560015: 'scriptjump', 0x55560016: 'subscript',
    0x55560020: 'goto', 0xA000007B: '{', 0xA000007D: '}',
}
SYSCOMMAND = {0x22220001: 'print', 0x22220002: 'lprint', 0x22220003: 'append', 0x22220004: 'draw',
              0x22220005: 'overrap', 0x22220006: 'select'}
SYSFUNCTION = {0x33330050: 'filmname', 0x33330051: 'storyname'}
# Operators: the word's high 16 bits say the kind (SCRIPT_CALCU and its sub-kinds), the low byte the character.
OPERATORS = {0xA000: {'=': '=', '!': '!', '+': '+', '-': '-', '*': '*', '/': '/', '%': '%', '&': '&', '^': '^', '|': '|'},
             0xA200: {'=': '==', '!': '=!', '+': '+=', '-': '-=', '*': '*=', '/': '/=', '%': '%=', '&': '&=', '^': '^=', '|': '|='},
             0xA300: {'=': '==', '&': '&&', '^': '^^', '|': '||'},
             0xA400: {'<': '<', '>': '>'},
             0xA500: {'<': '<=', '>': '>=', '=': '==', '!': '!='}}
ASSIGNMENTS = {'=', '=!', '+=', '-=', '*=', '/=', '%=', '&=', '^=', '|='}
PRECEDENCE = {'||': 1, '^^': 1, '&&': 2, '==': 3, '!=': 3, '<': 4, '>': 4, '<=': 4, '>=': 4,
              '|': 5, '^': 5, '&': 5, '+': 6, '-': 6, '*': 7, '/': 7, '%': 7}
NEGATED = {'==': '!=', '!=': '==', '<': '>=', '>=': '<', '>': '<=', '<=': '>'}
SKIPPED = {'print', 'lprint', 'append', 'draw', 'overrap', 'nop', 'endkoma', 'startmessage', 'data', 'other', '{', '}'}


def nnn_bytes(path):
    """A file as the game reads it: unscrambled (XOR 0xFF), from its .bak original when there is one."""
    if os.path.exists(path + '.bak'):
        path = path + '.bak'
    return bytes(b ^ 0xFF for b in open(path, 'rb').read())


def var_names(game):
    """var.fxf: 5 names a row, a variable's number being its row times 5 plus its column."""
    text = nnn_bytes(os.path.join(game, 'spt', 'var.fxf')).decode('cp932', 'replace')
    names = {}
    for row, line in enumerate(text.replace('\r', '').split('\n')):
        for column, name in enumerate(line.split(',')[:5]):
            if name.strip():
                names[row * 5 + column] = name.strip()
    return names


def user_names(game, list_name):
    """function.xtx and command.xtx: 'name,description' lines in plain Shift-JIS; a record's code is the line index."""
    path = os.path.join(game, 'spt', list_name)
    if not os.path.exists(path):
        return []
    lines = open(path, 'rb').read().decode('cp932', 'replace').replace('\r', '').split('\n')
    return [line.split(',')[0].strip() for line in lines if line.strip()]


def script_names(game):
    """project.xtx lists the scripts in plain Shift-JIS; the other .spt files of spt/ follow."""
    folder = os.path.join(game, 'spt')
    listed = []
    path = os.path.join(folder, 'project.xtx')
    if os.path.exists(path):
        listed = [n.strip() for n in open(path, 'rb').read().decode('cp932', 'replace').splitlines() if n.strip()]
    others = sorted(f[:-4] for f in os.listdir(folder) if f.lower().endswith('.spt'))
    return [n for n in listed if n in others] + [n for n in others if n not in listed]


class Names:
    def __init__(self, game):
        self.vars = var_names(game)
        self.functions = user_names(game, 'function.xtx')
        self.commands = user_names(game, 'command.xtx')

    def var(self, n):
        return '[%d %s]' % (n, self.vars[n]) if n in self.vars else '[%d]' % n


# Expressions, as trees: ('var', n), ('num', v), ('op', op, a, b), ('not', a); '?' for what the reader doesn't know.

def signed16(v):
    return v - 0x10000 if v & 0x8000 else v


def operand(word):
    if word >> 28 == 0x8:
        return ('var', word & 0xFFFF)
    if word >> 24 == 0x90:
        return ('num', signed16(word & 0xFFFF))
    return ('?', '%08X' % word)


def expression(w, p):
    """The expression at word p: (tree, words used). A single value, or SCRIPT_CALCU, a count and RPN tokens."""
    if w[p] != 0xA0000000:
        return operand(w[p]), 1
    n = w[p + 1]
    stack = []
    for token in w[p + 2:p + 2 + n]:
        kind = token >> 16
        if kind not in OPERATORS:
            stack.append(operand(token))
            continue
        op = OPERATORS[kind].get(chr(token & 0xFF), '?')
        if op == '!' and kind == 0xA000:
            stack[-1:] = [('not', stack[-1] if stack else ('?', ''))]
            continue
        b = stack.pop() if stack else ('?', '')
        a = stack.pop() if stack else ('?', '')
        stack.append(('op', op, a, b))
    return (stack[0] if len(stack) == 1 else ('?', 'stack %d' % len(stack))), n + 2


def negate(tree):
    if tree[0] == 'op' and tree[1] in NEGATED:
        return ('op', NEGATED[tree[1]], tree[2], tree[3])
    if tree[0] == 'not':
        return tree[1]
    return ('not', tree)


def show(tree, names, level=0):
    kind = tree[0]
    if kind == 'var':
        return names.var(tree[1])
    if kind == 'num':
        return str(tree[1])
    if kind == 'not':
        return 'not ' + show(tree[1], names, 9)
    if kind == 'op':
        op = tree[1]
        if op in ASSIGNMENTS:
            return '%s %s %s' % (show(tree[2], names), op, show(tree[3], names))
        mine = PRECEDENCE.get(op, 0)
        text = '%s %s %s' % (show(tree[2], names, mine), op, show(tree[3], names, mine + 1))
        return '(%s)' % text if mine < level else text
    return '?' + str(tree[1])


def slot_test(tree, slot_var):
    """The slot a dispatch condition selects: [slot] == N."""
    if slot_var is not None and tree[0] == 'op' and tree[1] == '==' and tree[2] == ('var', slot_var) and tree[3][0] == 'num':
        return tree[3][1]
    return None


def same_var_equality(a, b):
    """Two tests [v] == x and [v] == y of one variable, which can't both hold: the second needn't say 'not the first'."""
    return (a[0] == b[0] == 'op' and a[1] == b[1] == '==' and a[2] == b[2] and a[2][0] == 'var'
            and a[3][0] == b[3][0] == 'num')


class Script:
    def __init__(self, game, name):
        self.name = name
        data = nnn_bytes(os.path.join(game, 'spt', name + '.spt'))
        self.data = data
        self.w = struct.unpack('<%dI' % (len(data) // 4), data[:len(data) // 4 * 4])
        w = self.w
        self.texts = self._strings(w[4], w[5])
        self.symbols = self._strings(w[6], w[7])
        # The label table: word 8 entries at word 9, each a code address; a sub call names an entry.
        self.labels = [w[w[9] + i] for i in range(w[8])] if w[0] >= 10 and w[9] + w[8] <= len(w) else []
        self.records = []
        p = 0
        while p < len(w):
            size = w[p]
            if size == 0 or p + size > len(w):
                break
            self.records.append((p, size))
            p += size
        self.index = {p: i for i, (p, _) in enumerate(self.records)}

    def _strings(self, count, table):
        out = []
        for i in range(count):
            start = self.w[table + i] * 4
            end = self.data.index(b'\0', start)
            out.append(self.data[start:end].decode('cp932', 'replace'))
        return out

    def symbol(self, i):
        return self.symbols[i] if 0 <= i < len(self.symbols) else '?%d' % i

    def record(self, i, names):
        """Record i as a statement: a dict with 'kind' and its fields."""
        p, size = self.records[i]
        w = self.w
        ident = IDENTIFY.get(w[p + 1], 'other')
        code = w[p + 2] if size > 2 else 0
        s = {'addr': p, 'size': size}
        if ident == 'control':
            kind = CONTROL.get(code, 'other')
            s['kind'] = kind
            if kind in ('if', 'elsif', 'while'):
                s['cond'] = expression(w, p + 3)[0]
            elif kind == 'case':
                s['value'] = w[p + 3] & 0xFFFF
            elif kind == 'sub':
                s['entry'] = w[p + 3]
            elif kind in ('script', 'subscript', 'scriptjump'):
                s['target'] = self.symbol(w[p + 3])
            elif kind == 'goto':
                s['target'] = w[p + 3]
            elif kind == '{':
                s['end'] = p + w[p + 3]
            return s
        if ident == 'calcu':
            s['kind'] = 'calc'
            s['expr'] = expression(w, p + 3)[0]
            return s
        if ident in ('function', 'command'):
            table = names.functions if ident == 'function' else names.commands
            s['kind'] = ident
            s['name'] = table[code] if code < len(table) else '%s#%d' % (ident, code)
            params, q = [], p + 4
            for _ in range(w[p + 3]):
                tree, used = expression(w, q)
                params.append(tree)
                q += used
            s['params'] = params
            return s
        if ident == 'syscommand':
            kind = SYSCOMMAND.get(code, 'other')
            s['kind'] = kind
            if kind == 'select':
                # [count][question, when the last word is 1][options…][choice number, …][has question]. Unless the
                # record is count + 5 words, its last word counts the questions (execscript.cpp); MinDeaD BlooD's
                # records have one word more than EXTRAVAGANZA's.
                count, has_question = w[p + 3], 0
                if size != count + 5:
                    has_question = w[p + size - 1]
                    if has_question > 1 or 4 + has_question + count > size - 1:
                        has_question = 0
                s['question'] = self.symbol(w[p + 4]) if has_question else None
                s['options'] = [self.symbol(w[p + 4 + has_question + k]) for k in range(count)]
            return s
        if ident == 'sysfunction':
            kind = SYSFUNCTION.get(code, 'other')
            s['kind'] = kind
            if kind in ('filmname', 'storyname'):
                s['name'] = self.symbol(w[p + 4])
            return s
        s['kind'] = 'other'
        return s


def parse(script, names):
    """The script as a tree of statements. Blocks are '{' records whose word 3 jumps past the matching '}'; an if is
    followed by its elsif and else branches, and a select by its cases."""
    records = script.records

    def body(i):
        """The body after a control record at index i: (statements, next index)."""
        if i >= len(records):
            return [], i
        s = script.record(i, names)
        if s['kind'] == '{':
            end = s['end']
            stop = script.index.get(end, len(records))
            return sequence(i + 1, stop), stop
        return sequence(i, i + 1), i + 1

    def sequence(i, stop):
        out = []
        while i < stop:
            s = script.record(i, names)
            if s['kind'] in ('if', 'elsif', 'else', 'while', 'case'):
                s['body'], i = body(i + 1)
            else:
                i += 1
            out.append(s)
        return group(out)

    return sequence(0, len(records))


def group(statements):
    """Joins an if with its elsif and else branches, and a select with its cases."""
    out = []
    for s in statements:
        kind = s['kind']
        if kind in ('elsif', 'else') and out and out[-1]['kind'] == 'chain' and not out[-1].get('closed'):
            out[-1]['branches'].append((s.get('cond'), s['body']))
            if kind == 'else':
                out[-1]['closed'] = True
            continue
        if kind == 'case' and out and out[-1]['kind'] == 'select':
            out[-1]['cases'].append((s['value'], s['body']))
            continue
        if kind == 'if':
            out.append({'kind': 'chain', 'addr': s['addr'], 'branches': [(s['cond'], s['body'])]})
            continue
        if kind == 'select':
            s['cases'] = []
        if kind == 'endif' and out and out[-1]['kind'] == 'chain':
            out[-1]['closed'] = True
            continue
        out.append(s)
    return out


def choice_option(options, n):
    """Option n of a choice, counting from 1 (GetCase in execscript.cpp)."""
    return clean(options[n - 1]) if 1 <= n <= len(options) else '?%d' % n


def value(tree):
    """What an expression gives: an assignment gives its variable, set to the right side (execscript.cpp leaves the
    variable on the stack), so mita([slot] = 1082, 3) names node 1082."""
    while tree[0] == 'op' and tree[1] == '=':
        tree = tree[3]
    return tree


def atom(cond):
    """A test of one variable against a number: (var, op, number), else None."""
    if cond[0] == 'op' and cond[1] in NEGATED and cond[2][0] == 'var' and cond[3][0] == 'num':
        return cond[2][1], cond[1], cond[3][1]
    return None


def consistent(conds):
    """False when two tests of one variable can't both hold, such as [v] == 1 and [v] != 1."""
    tests = collections.defaultdict(list)
    for c in conds:
        a = atom(c)
        if a:
            tests[a[0]].append(a[1:])
    for checks in tests.values():
        if len(checks) < 2:
            continue
        candidates = {n for _, n in checks} | {n + 1 for _, n in checks} | {n - 1 for _, n in checks}
        ok = lambda x: all({'==': x == n, '!=': x != n, '<': x < n, '>': x > n, '<=': x <= n, '>=': x >= n}[op]
                           for op, n in checks)
        if not any(ok(x) for x in candidates | {-99999, 99999}):
            return False
    return True


def simplify(conds):
    """The conditions without repeats, and without [v] != x when [v] == y also holds."""
    out = []
    equal = {a[0] for a in map(atom, conds) if a and a[1] == '=='}
    for c in conds:
        a = atom(c)
        if a and a[1] != '==' and a[0] in equal:
            continue
        if c not in out:
            out.append(c)
    return out


class Walker:
    """Follows every path through a script, with the conditions that lead there, and records what each path does.
    A path is (conditions, slot): the tests that hold on it, and the chart node whose dispatch branch it's in. A path
    ends at next, exit or end, and at a return outside a sub; tests that contradict each other drop the path."""

    LIMIT = 256

    def __init__(self, script, names, slot_var):
        self.script = script
        self.names = names
        self.slot_var = slot_var
        self.tree = parse(script, names)
        self.events = []
        self.truncated = False
        self.stops = 0

    def entry_body(self, entry):
        """The top-level statements from a label to its return."""
        if entry >= len(self.script.labels):
            return []
        address = self.script.labels[entry]
        out, started = [], False
        for s in self.tree:
            if s['addr'] == address:
                started = True
            if started:
                out.append(s)
                if s['kind'] == 'return':
                    break
        return out

    def emit(self, kind, path, stack, **fields):
        conds, slot = path
        self.events.append(dict(kind=kind, script=self.script.name, conds=simplify(conds), slot=slot,
                                via=list(stack), **fields))

    def run(self):
        self.walk(self.tree, [((), None)], [])

    def walk(self, statements, paths, stack):
        """Runs the statements on each path: (paths that go on past them, paths that returned)."""
        returned = []
        for s in statements:
            if not paths:
                break
            kind = s['kind']
            if kind == 'chain':
                paths, back = self.chain(s, paths, stack)
                returned += back
            elif kind == 'while':
                inside, back = self.walk(s['body'], [(c + (s['cond'],), slot) for c, slot in paths], stack)
                returned += back
                paths = paths + inside
            elif kind == 'select':
                after = []
                for path in paths:
                    self.emit('select', path, stack, question=s['question'], options=s['options'], addr=s['addr'])
                    going_on, stopped = [], False
                    for value_, body in s['cases']:
                        option = choice_option(s['options'], value_)
                        stops = self.stops
                        inside, back = self.walk(body, [(path[0] + (('raw', 'choice "%s"' % option),), path[1])], stack)
                        returned += back
                        if back or self.stops != stops or not inside:
                            stopped = True
                        going_on += inside
                    after += going_on if stopped else [path]
                paths = self.dedupe(after)
            elif kind == 'sub':
                entry = s['entry']
                if entry in stack or len(stack) > 30:
                    continue
                inside, back = self.walk(self.entry_body(entry), paths, stack + [entry])
                paths = self.dedupe(inside + back)
            elif kind == 'return':
                if stack:
                    returned += paths
                else:
                    self.stops += 1
                paths = []
            elif kind in ('next', 'exit', 'end'):
                for path in paths:
                    self.emit('stop', path, stack, how=kind, addr=s['addr'])
                self.stops += 1
                paths = []
            else:
                for path in paths:
                    if kind == 'calc':
                        self.emit('calc', path, stack, expr=s['expr'], addr=s['addr'])
                    elif kind in ('function', 'command'):
                        self.emit(kind, path, stack, name=s['name'], params=[value(p) for p in s['params']], addr=s['addr'])
                    elif kind in ('script', 'subscript', 'scriptjump'):
                        self.emit('script', path, stack, target=s['target'], how=kind, addr=s['addr'])
                    elif kind == 'filmname':
                        self.emit('scene', path, stack, name=s['name'], addr=s['addr'])
        return paths, returned

    def branches(self, s, conds, slot=None):
        """Each way through an if chain: (its conditions, the slot it selects or None, its body). A chain without an
        else has one more way, past every branch, with an empty body. A path already in a node's branch (slot) takes
        only that node's branch of a later dispatch, or none."""
        out, prior = [], []
        for cond, body in s['branches']:
            branch, tested = list(conds), None
            if cond is not None:
                tested = slot_test(cond, self.slot_var)
                if slot is not None and tested is not None:
                    if tested != slot:
                        prior.append(cond)
                        continue
                    return [(branch, tested, body)]
                branch += [negate(p) for p in prior
                           if not same_var_equality(p, cond) and slot_test(p, self.slot_var) is None]
                if tested is None:
                    branch.append(cond)
                prior.append(cond)
            elif len(prior) > 1 and all(same_var_equality(p, prior[0]) for p in prior):
                values = ', '.join(str(p[3][1]) for p in prior)
                branch.append(('raw', '%s is none of %s' % (show(prior[0][2], self.names), values)))
            else:
                branch += [negate(p) for p in prior if slot_test(p, self.slot_var) is None]
            out.append((branch, tested, body))
        if s['branches'][-1][0] is not None:
            out.append((list(conds) + [negate(p) for p in prior if slot_test(p, self.slot_var) is None], None, []))
        return [b for b in out if consistent(b[0])]

    def chain(self, s, paths, stack):
        """Runs an if chain on each path: (paths that go on past it, paths that returned). A path that goes on keeps the
        branch's tests only when another branch stops; past a dispatch it's no longer in the node's branch."""
        after, returned = [], []
        for conds, slot in paths:
            going_on, stopped = [], False
            for branch, tested, body in self.branches(s, conds, slot):
                stops = self.stops
                inside, back = self.walk(body, [(tuple(branch), tested if tested is not None else slot)], stack)
                returned += back
                if back or self.stops != stops or not inside:
                    stopped = True
                going_on += [(tuple(c), branch_slot) for c, branch_slot in inside]
            after += going_on if stopped else ([(conds, slot)] if going_on else [])
        after = self.dedupe(after)
        if len(after) > self.LIMIT:
            self.truncated = True
            after = self.dedupe([((), slot) for _, slot in after])
        return after, returned

    @staticmethod
    def dedupe(paths):
        out, seen = [], set()
        for path in paths:
            key = (path[0], path[1])
            if key not in seen:
                seen.add(key)
                out.append(path)
        return out


# Charts: chart/chartN.fxf, '@slot variants x y next... description...', words split at spaces (chartList.cpp).

def charts(game):
    out = {}
    folder = os.path.join(game, 'chart')
    if not os.path.isdir(folder):
        return out
    for n in range(1, 100):
        path = os.path.join(folder, 'chart%d.fxf' % n)
        if not os.path.exists(path) and not os.path.exists(path + '.bak'):
            continue
        # The engine splits on ASCII spaces alone: a title may hold full-width ones.
        words = re.split(r'[ \t\r\n]+', nnn_bytes(path).decode('cp932', 'replace').strip())
        nodes = collections.OrderedDict()
        current = None
        for word in words[1:]:
            if word.startswith('@'):
                current = {'slot': int(word[1:]), 'fields': [], 'next': [], 'desc': [], 'teaser': [], 'map': n}
                nodes[current['slot']] = current
            elif current is not None:
                current['fields'].append(word)
                k = len(current['fields'])
                if k == 1:
                    current['variants'] = max(1, int(word)) if re.fullmatch(r'-?\d+', word) else 1
                elif k <= 3:
                    pass
                elif re.fullmatch(r'-?\d+', word):
                    current['next'].append(int(word))
                elif word.startswith('$'):
                    current['var'] = word[1:]
                elif word.startswith('!'):
                    current['teaser'].append(word[1:])
                else:
                    current['desc'].append(word)
        for node in nodes.values():
            node['title'] = clean(node['desc'][0]) if node['desc'] else ''
        # A patched chart (its original kept as .bak) shows the player other titles: keep them too.
        if os.path.exists(path + '.bak'):
            shown = bytes(b ^ 0xFF for b in open(path, 'rb').read()).decode('cp932', 'replace')
            for m in re.finditer(r'@(\d+)[ \t][^@]*?(【[^】]*】)', shown):
                node = nodes.get(int(m.group(1)))
                if node is not None and clean(m.group(2)) != node['title']:
                    node['shown'] = unicodedata.normalize('NFKC', clean(m.group(2)))
        out[n] = nodes
    return out


def clean(text):
    """A chart string without its colour codes (#黄, #赤: '#' and one character)."""
    return re.sub(r'#.', '', text).strip()


def game_events(game, names):
    events = []
    slot_var = next((n for n, v in names.vars.items() if v == 'スロット番号'), None)
    for name in script_names(game):
        try:
            script = Script(game, name)
        except (ValueError, struct.error, IndexError) as error:
            print('<!-- %s.spt not read: %s -->' % (name, error))
            continue
        walker = Walker(script, names, slot_var)
        walker.run()
        if walker.truncated:
            print('<!-- %s.spt: too many paths; some conditions were dropped -->' % name)
        events.extend(walker.events)
    return events


def where(event, nodes_by_slot):
    slot = event['slot']
    if slot is not None:
        node = nodes_by_slot.get(slot)
        return 'node %d%s' % (slot, ' 【%s】' % node['title'].strip('【】') if node and node['title'] else '')
    return '%s.spt' % event['script']


def conditions(event, names):
    return ' and '.join(c[1] if c[0] == 'raw' else show(c, names) for c in event['conds'])


def routes(game):
    names = Names(game)
    maps = charts(game)
    nodes_by_slot = {slot: node for nodes in maps.values() for slot, node in nodes.items()}
    events = game_events(game, names)
    predecessors = collections.defaultdict(list)
    for slot, node in nodes_by_slot.items():
        for nxt in node['next']:
            predecessors[nxt].append(slot)

    by_slot = collections.defaultdict(list)
    for e in events:
        by_slot[e['slot']].append(e)
    reverse = collections.defaultdict(list)  # node -> (event, state) for eraberu calls naming it
    for e in events:
        if e['kind'] == 'function' and e['name'] == 'eraberu' and len(e['params']) >= 2 and e['params'][0][0] == 'num':
            reverse[e['params'][0][1]].append(e)

    print('# Route report: %s' % os.path.basename(os.path.normpath(game)))
    print()
    print('Made by `nnn_routes.py routes` from the compiled scripts, `spt/var.fxf` and the chart maps. '
          'Conditions are the scripts\' own tests; `eraberu(node, 0)` closes a chart node and `eraberu(node, 1)` '
          'opens it again (every node starts open); `mita(node, k)` marks variant k of a node seen; "the story ends '
          'here" is `exit`, which saves the global variables (200-299) and leaves the game, an ending.')
    print()

    def line_for(e):
        cond = conditions(e, names)
        prefix = '- **if %s:** ' % cond if cond else '- '
        kind = e['kind']
        if kind == 'calc':
            return prefix + 'sets %s' % show(e['expr'], names)
        if kind in ('function', 'command'):
            params = ', '.join(show(p, names) for p in e['params'])
            if e['name'] == 'eraberu' and len(e['params']) >= 2 and e['params'][1][0] == 'num':
                target = e['params'][0][1] if e['params'][0][0] == 'num' else None
                node = nodes_by_slot.get(target)
                title = ' 【%s】' % node['title'].strip('【】') if node and node['title'] else ''
                return prefix + '%s node %s%s' % ('opens' if e['params'][1][1] else 'closes', params.split(',')[0], title)
            if e['name'] == 'mita':
                return prefix + 'counts variant %s of node %s as seen' % (show(e['params'][1], names) if len(e['params']) > 1 else '?', show(e['params'][0], names))
            return prefix + '%s %s(%s)' % (kind, e['name'], params)
        if kind == 'script':
            return prefix + '%s "%s"' % (e['how'], e['target'])
        if kind == 'select':
            question = '"%s": ' % clean(e['question'].lstrip('%')) if e.get('question') else ''
            return prefix + 'asks %s%s' % (question, ' / '.join('"%s"' % clean(o) for o in e['options']))
        if kind == 'stop' and e['how'] == 'exit':
            # exit saves the global variables and leaves the game: an ending, whatever lines the chart draws on.
            return prefix + '**the story ends here** (exit)'
        return None

    for n, nodes in maps.items():
        print('## Chart %d (%d nodes)' % (n, len(nodes)))
        print()
        for slot, node in nodes.items():
            heading = '### %d %s' % (slot, node['title'])
            if node.get('shown'):
                heading += ' (in the game: %s)' % node['shown']
            print(heading)
            print()
            facts = []
            if node['variants'] > 1:
                facts.append('%d variants' % node['variants'])
            if predecessors[slot]:
                facts.append('after %s' % ', '.join(str(p) for p in predecessors[slot]))
            if node['next']:
                facts.append('leads to %s' % ', '.join(str(x) for x in node['next']))
            if node.get('var'):
                facts.append('shown only while %s is set' % node['var'])
            if facts:
                print('- ' + '; '.join(facts))
            scenes = [e['name'] for e in by_slot.get(slot, []) if e['kind'] == 'scene']
            if scenes:
                print('- scenes: ' + ', '.join(dict.fromkeys(scenes)))
            seen = set()
            for e in by_slot.get(slot, []):
                text = line_for(e)
                if text and text not in seen:
                    seen.add(text)
                    print(text)
            for e in reverse.get(slot, []):
                state = 'opened' if e['params'][1] == ('num', 1) else 'closed'
                cond = conditions(e, names)
                print('- **%s by** %s%s' % (state, where(e, nodes_by_slot), ' if %s' % cond if cond else ''))
            print()

    print('## Outside the charts')
    print()
    for e in events:
        if e['slot'] is None or e['slot'] not in nodes_by_slot:
            text = line_for(e)
            if text:
                print('%s (%s.spt @%X%s)' % (text, e['script'], e['addr'], ', node %d' % e['slot'] if e['slot'] else ''))
    print()

    print('## Flags')
    print()
    print('Every variable a condition tests, with where it is set and tested.')
    print()
    tested = collections.defaultdict(list)
    setters = collections.defaultdict(list)

    def variables(tree):
        if tree[0] == 'var':
            yield tree[1]
        elif tree[0] == 'op':
            yield from variables(tree[2])
            yield from variables(tree[3])
        elif tree[0] == 'not':
            yield from variables(tree[1])

    for e in events:
        for c in e['conds'] if e['kind'] != 'stop' else []:
            if c[0] != 'raw':
                for v in variables(c):
                    tested[v].append(e)
        if e['kind'] == 'calc' and e['expr'][0] == 'op' and e['expr'][1] in ASSIGNMENTS and e['expr'][2][0] == 'var':
            setters[e['expr'][2][1]].append(e)
    slot_var = next((n for n, v in names.vars.items() if v == 'スロット番号'), None)
    for v in sorted(set(tested) | {k for k in setters if k >= 200}):
        if v == slot_var:
            continue
        print('### %s' % names.var(v))
        print()
        lines = []
        for e in setters.get(v, []):
            cond = conditions(e, names)
            lines.append('- set: %s at %s%s' % (show(e['expr'], names), where(e, nodes_by_slot), ' if %s' % cond if cond else ''))
        places = sorted({where(e, nodes_by_slot) for e in tested.get(v, [])})
        if places:
            lines.append('- tested at: ' + ', '.join(places))
        for line in dict.fromkeys(lines):
            print(line)
        print()


def dump(game, name, start=0, stop=None):
    names = Names(game)
    script = Script(game, name)
    labels = collections.defaultdict(list)
    for i, address in enumerate(script.labels):
        labels[address].append(i)
    for i, (p, size) in enumerate(script.records):
        if p < start or (stop is not None and p > stop):
            continue
        if p in labels:
            print('-- entry %s' % ', '.join(str(k) for k in labels[p]))
        s = script.record(i, names)
        kind = s['kind']
        if kind in SKIPPED - {'{', '}'} or kind == 'endkoma':
            continue
        if kind in ('if', 'elsif', 'while'):
            text = '%s %s' % (kind, show(s['cond'], names))
        elif kind == 'case':
            text = 'case %d' % s['value']
        elif kind == 'sub':
            target = script.labels[s['entry']] if s['entry'] < len(script.labels) else None
            text = 'sub entry %d -> @%s' % (s['entry'], '%X' % target if target is not None else '?')
        elif kind in ('script', 'subscript', 'scriptjump'):
            text = '%s "%s"' % (kind, s['target'])
        elif kind == 'goto':
            text = 'goto @%X' % s['target']
        elif kind == '{':
            text = '{ (to @%X)' % s['end']
        elif kind == 'calc':
            text = 'calc %s' % show(s['expr'], names)
        elif kind in ('function', 'command'):
            text = '%s %s(%s)' % (kind, s['name'], ', '.join(show(t, names) for t in s['params']))
        elif kind == 'select':
            question = '%s: ' % s['question'] if s['question'] else ''
            text = 'select %s%s' % (question, ' / '.join('"%s"' % o for o in s['options']))
        elif kind in ('filmname', 'storyname'):
            text = '%s "%s"' % (kind, s['name'])
        else:
            text = kind
        print('@%X %s' % (p, text))


def main(args):
    if len(args) >= 3 and args[0] == 'dump':
        start = int(args[3], 16) if len(args) > 3 else 0
        stop = int(args[4], 16) if len(args) > 4 else None
        dump(args[1], args[2], start, stop)
        return
    if len(args) == 2 and args[0] == 'routes':
        routes(args[1])
        return
    print('Usage: nnn_routes.py dump <game> <script> [<from> [<to>]] | routes <game>')
    sys.exit(2)


if __name__ == '__main__':
    main(sys.argv[1:])
