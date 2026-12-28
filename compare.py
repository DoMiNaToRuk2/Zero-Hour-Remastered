# Compares two .NET programs byte by byte after setting equal the build time and the random build number (MVID), which the
# compiler makes new for every build. Usage: compare.py <public setup> <built here>
import hashlib, struct, sys, uuid
def u16(b, o): return struct.unpack_from('<H', b, o)[0]
def u32(b, o): return struct.unpack_from('<I', b, o)[0]
def mvid(b):
    i = b.index(b'BSJB'); p = i + 16 + u32(b, i + 12) + 2; n = u16(b, p); p += 2
    for _ in range(n):
        off, size = u32(b, p), u32(b, p + 4); e = b.index(b'\0', p + 8); name = b[p + 8:e]
        if name == b'#GUID':
            assert size == 16, 'one GUID expected, found %d bytes' % size
            return b[i + off:i + off + 16]
        p += 8 + ((e - p - 8) // 4 + 1) * 4
    raise SystemExit('no GUID heap')
pub, new = (open(f, 'rb').read() for f in sys.argv[1:3])
print('public setup :', len(pub), 'bytes, SHA-256', hashlib.sha256(pub).hexdigest())
print('built here   :', len(new), 'bytes, SHA-256', hashlib.sha256(new).hexdigest())
pe = u32(new, 0x3c); a, b = mvid(pub), mvid(new); fixed = bytearray(new)
print('build time   :', u32(pub, u32(pub, 0x3c) + 8), 'and', u32(new, pe + 8)); print('build number :', uuid.UUID(bytes_le=a), 'and', uuid.UUID(bytes_le=b))
fixed[pe + 8:pe + 12] = pub[pe + 8:pe + 12]
fixed = bytes(fixed)
for f in (lambda g: g, lambda g: str(uuid.UUID(bytes_le=g)).upper().encode(), lambda g: str(uuid.UUID(bytes_le=g)).encode()):
    print('  places with the build number:', fixed.count(f(b))); fixed = fixed.replace(f(b), f(a))
print('after setting those equal: SHA-256', hashlib.sha256(fixed).hexdigest())
if fixed == pub: print('RESULT: IDENTICAL. Every byte of the public setup comes from this source code.'); sys.exit(0)
diff = [i for i in range(min(len(pub), len(fixed))) if pub[i] != fixed[i]]
print('RESULT: DIFFERENT.', len(diff), 'bytes differ, length', len(pub), 'and', len(fixed))
for i in diff[:60]: print(hex(i), pub[max(0, i - 8):i + 16], fixed[max(0, i - 8):i + 16])
sys.exit(1)
