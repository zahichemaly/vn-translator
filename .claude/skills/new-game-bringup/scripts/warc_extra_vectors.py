# Known answers for vnt's Shiina Rio 2.49+ extra steps and decode table (tests/Vnt.ShiinaRio.Tests/KnownSchemesTests.cs),
# written independently from GARbro's description of its ExtraCrypt classes and Decrypt2 (MIT, see
# THIRD-PARTY-NOTICES.md). The inputs are synthetic and rebuilt the same way by the tests. Prints SHA-256 digests.
# Usage: python -I -X utf8 warc_extra_vectors.py
import hashlib
import struct

M32 = 0xFFFFFFFF
SEED = 0xB22133D9


def data():
    return bytearray((i * 7 + 3) & 0xFF for i in range(0x500))


TABLE = bytes((i * 31 + 5) & 0xFF for i in range(3266))
DECODE = bytes((i * 13 + 1) & 0xFF for i in range(0x2000))


def xorshift(buf, starts, size):
    k = [(SEED + s) & M32 for s in starts]
    for i in range(size):
        t = (k[3] ^ (k[3] << 11)) & M32
        j = (t ^ k[0] ^ ((t ^ (k[0] >> 11)) >> 8)) & M32
        k = [j, k[0], k[1], k[2]]
        buf[i] ^= TABLE[j % len(TABLE)]


def library_rand(buf):
    k = SEED
    for i in range(0x100):
        k = (0x343FD * k + 0x269EC3) & M32
        buf[i] ^= TABLE[((k >> 16) & 0x7FFF) % len(TABLE)]


def adler(buf):
    a, b = 1, 0
    for x in buf:
        a = (a + x) % 65521
        b = (b + a) % 65521
    return (b << 16) | a


def xor_word(buf, at, value):
    for j in range(4):
        buf[at + j] ^= (value >> (8 * j)) & 0xFF


def crc_normal(buf):
    crc = 0xFFFFFFFF
    for b in buf:
        crc ^= b << 24
        for _ in range(8):
            crc = ((crc << 1) ^ 0x04C11DB7) & M32 if crc & 0x80000000 else (crc << 1) & M32
    return crc


def decode(buf):
    crc = crc_normal(buf[:0x100])
    for i in range(0x40):
        idx = struct.unpack_from("<I", buf, 0x100 + 4 * i)[0] & 0x1FFC
        xor_word(buf, 0x200 + 4 * i, struct.unpack_from("<I", DECODE, idx)[0] ^ crc)


def digest(buf):
    return hashlib.sha256(bytes(buf)).hexdigest()


cases = {
    "ShojoMamaCrypt": lambda b: xorshift(b, (1, 4, 2, 3), 0xFF),
    "YuruPlusCrypt": lambda b: xorshift(b, (4, 3, 2, 1), 0x100),
    "TestamentCrypt": lambda b: xorshift(b, (3, 2, 1, 0), 0xFF),
    "MakiFesCrypt": library_rand,
    "KeyAdlerCrypt": lambda b: xor_word(b, 0x204, adler(b[:0x100])),
}
for name, step in cases.items():
    b = data()
    step(b)
    print(f"{name} before unpacking: {digest(b)}")
b = data()
xor_word(b, 0x204, SEED)
print(f"after unpacking (seed at 0x204): {digest(b)}")
b = data()
decode(b)
print(f"decode table: {digest(b)}")
# UshimitsuCrypt: only after unpacking, the first 0x40 words XORed with the key (GARbro's m_key), from 0x100 bytes.
b = data()
for i in range(0x40):
    xor_word(b, 4 * i, SEED)
print(f"UshimitsuCrypt after unpacking: {digest(b)}")
