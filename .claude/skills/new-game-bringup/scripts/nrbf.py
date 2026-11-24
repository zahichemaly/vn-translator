# Research probe: a small reader for .NET's binary serialization format (MS-NRBF), enough to read GARbro's game
# database (Formats.dat after its 12-byte header, zlib-decompressed). Objects become Obj (class name and fields),
# lists or bytes; references are resolved afterwards.
import struct


class Obj:
    def __init__(self, cls, fields):
        self.cls, self.fields = cls, fields

    def __repr__(self):
        return f"Obj({self.cls}, {list(self.fields)})"


class Ref:
    def __init__(self, id_):
        self.id = id_


class Nulls:
    def __init__(self, n):
        self.n = n


PRIM = {1: "?", 2: "B", 6: "d", 7: "h", 8: "i", 9: "q", 10: "b", 11: "f", 12: "q", 13: "q", 14: "H", 15: "I", 16: "Q"}


class Reader:
    def __init__(self, data):
        self.d, self.p = data, 0
        self.objects, self.classes = {}, {}

    def u8(self):
        v = self.d[self.p]
        self.p += 1
        return v

    def i32(self):
        v = struct.unpack_from("<i", self.d, self.p)[0]
        self.p += 4
        return v

    def lps(self):
        length, shift = 0, 0
        while True:
            b = self.u8()
            length |= (b & 0x7F) << shift
            shift += 7
            if b < 0x80:
                break
        s = self.d[self.p:self.p + length].decode("utf-8")
        self.p += length
        return s

    def prim(self, t):
        if t == 18:
            return self.lps()
        if t == 3:
            first = self.d[self.p]
            n = 1 if first < 0x80 else 2 if first < 0xE0 else 3 if first < 0xF0 else 4
            s = self.d[self.p:self.p + n].decode("utf-8")
            self.p += n
            return s
        if t == 5:
            return self.lps()
        fmt = PRIM[t]
        v = struct.unpack_from("<" + fmt, self.d, self.p)[0]
        self.p += struct.calcsize(fmt)
        return v

    def class_info(self):
        oid, name, count = self.i32(), self.lps(), None
        count = self.i32()
        members = [self.lps() for _ in range(count)]
        return oid, name, members

    def type_info(self, count):
        kinds = [self.u8() for _ in range(count)]
        extra = []
        for k in kinds:
            if k in (0, 7):
                extra.append(self.u8())
            elif k == 3:
                extra.append(self.lps())
            elif k == 4:
                extra.append((self.lps(), self.i32()))
            else:
                extra.append(None)
        return list(zip(kinds, extra))

    def values(self, name, members, types):
        fields = {}
        for member, (kind, extra) in zip(members, types):
            fields[member] = self.prim(extra) if kind == 0 else self.record()
        return fields

    def record(self):
        t = self.u8()
        if t == 0:
            self.p += 16
            return self.record()
        if t == 12:
            self.i32()
            self.lps()
            return self.record()
        if t in (4, 5):
            oid, name, members = self.class_info()
            types = self.type_info(len(members))
            if t == 5:
                self.i32()
            self.classes[oid] = (name, members, types)
            obj = Obj(name, self.values(name, members, types))
            self.objects[oid] = obj
            return obj
        if t in (2, 3):
            raise ValueError(f"class record without types at {self.p:#x}")
        if t == 1:
            oid, meta = self.i32(), self.i32()
            name, members, types = self.classes[meta]
            self.classes[oid] = (name, members, types)
            obj = Obj(name, self.values(name, members, types))
            self.objects[oid] = obj
            return obj
        if t == 6:
            oid = self.i32()
            s = self.lps()
            self.objects[oid] = s
            return s
        if t == 8:
            return self.prim(self.u8())
        if t == 9:
            return Ref(self.i32())
        if t == 10:
            return None
        if t == 11:
            return StopIteration
        if t == 13:
            return Nulls(self.u8())
        if t == 14:
            return Nulls(self.i32())
        if t == 15:
            oid, n, pt = self.i32(), self.i32(), self.u8()
            if pt == 2:
                v = bytes(self.d[self.p:self.p + n])
                self.p += n
            else:
                v = [self.prim(pt) for _ in range(n)]
            self.objects[oid] = v
            return v
        if t in (16, 17):
            oid, n = self.i32(), self.i32()
            v = self.elements(n, None)
            self.objects[oid] = v
            return v
        if t == 7:
            oid, kind, rank = self.i32(), self.u8(), self.i32()
            lengths = [self.i32() for _ in range(rank)]
            if kind in (3, 4, 5):
                [self.i32() for _ in range(rank)]
            (bt, extra), = self.type_info(1)
            n = 1
            for x in lengths:
                n *= x
            v = [self.prim(extra) for _ in range(n)] if bt == 0 else self.elements(n, None)
            if bt == 0 and extra == 2:
                v = bytes(v)
            self.objects[oid] = v
            return v
        raise ValueError(f"record type {t} at {self.p - 1:#x}")

    def elements(self, n, _):
        out = []
        while len(out) < n:
            r = self.record()
            if isinstance(r, Nulls):
                out.extend([None] * r.n)
            else:
                out.append(r)
        return out

    def resolve(self, v, seen=None):
        if isinstance(v, Ref):
            return self.objects.get(v.id)
        return v

    def read_all(self):
        roots = []
        while self.p < len(self.d):
            r = self.record()
            if r is StopIteration:
                break
            roots.append(r)
        return roots
