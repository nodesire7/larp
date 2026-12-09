# worldsmith by worldsmithh; GPL-3.0-or-later. See upstream NOTICE.md.
"""Recover exact affected build, fail closed on any mismatch."""
import argparse, hashlib, struct, zipfile
from pathlib import Path
MASK=(1<<64)-1
EXPECTED='b2b2f15fec4677bbeb984b124b8ea81c2daef38562c70dd67adc1dfa87231456'
NAMES=set('animals.tsv appearance.txt emotes.tsv ipl-names.tsv liveries.tsv names.txt names2.txt ped-models.tsv prop-catalogue.tsv property-names.tsv props.txt unique-variants.tsv vehicle-names.txt vehicle-presets.tsv vehicle-slots.tsv vehicles.txt wardrobe.txt weapon-models.txt weapon-presets.txt'.split())
ZIP_HASH='e4b8264949a28d107ff3c01f5a7fc021dc113dc35bf8d0a73585d5195a14930c'
def digest(b): return hashlib.sha256(b).hexdigest()
def recover(source):
    if digest(source)!=EXPECTED: raise ValueError('Unsupported DLL SHA256')
    b=source[0x376dd:]
    def read(a,n):
        o=a-0x1802ef000+0x2eda00
        if o<0 or n<0 or o+n>len(b): raise ValueError('Invalid data address')
        return b[o:o+n]
    def chunk(i):
        p,n=struct.unpack('<QQ',read(0x18097ab78+16*i,16))
        if not 0<n<=48: raise ValueError('Invalid chunk length')
        return read(p,n)
    def rotate(v,i):
        r=i%8
        return ((v>>r)|(v<<(8-r)))&255
    result={}
    for a in range(0x1804100a8,0x180410438,48):
        p,n,seed,size,idx,count=struct.unpack('<6Q',read(a,48))
        name=read(p,n).decode('ascii')
        if name not in NAMES or name in result or count!=(size+47)//48: raise ValueError('Invalid descriptor')
        ids=struct.unpack('<%dH'%count,read(idx,2*count))
        state=seed^0xc2b2ae3d27d4eb4f
        key=bytearray()
        for _ in range(size):
            state^=(state<<13)&MASK; state^=state>>7; key.append(state&255); state^=(state<<17)&MASK
        raw=bytearray()
        for j,i in enumerate(ids):
            pos=j*48; length=min(48,size-pos); opts=[]
            for k in (i,i+65536):
                if k>=118321: continue
                q=chunk(k)
                if len(q)!=length: continue
                t=bytes(rotate(v,h) for h,v in enumerate(q,pos))
                z=bytes(t[h]^t[h-1]^key[pos+h] for h in range(1,len(t)))
                score=sum(v in (9,10,13) or 32<=v<127 for v in z)
                opts.append((score,k,q))
            opts.sort(reverse=True)
            if not opts or (len(opts)>1 and opts[0][0]==opts[1][0]): raise ValueError(f'Ambiguous chunk {name}:{j}')
            raw.extend(opts[0][2])
        t=bytearray(rotate(v,i) for i,v in enumerate(raw))
        for i in range(len(t)-1,0,-1): t[i]^=t[i-1]
        data=bytes(v^k for v,k in zip(t,key))
        st=data.decode('utf8')
        if any(ord(c)<32 and c not in '\t\r\n' for c in st): raise ValueError(f'Integrity failure: {name}')
        result[name]=data
        print(name,len(data),len(st.splitlines()))
    if result.keys()!=NAMES or len(result['vehicles.txt'].splitlines())!=327: raise ValueError('Incomplete recovery')
    return result

def main():
    ap=argparse.ArgumentParser(); ap.add_argument('dll',type=Path); ap.add_argument('zip',type=Path); a=ap.parse_args()
    data=recover(a.dll.read_bytes())
    import io
    buf=io.BytesIO()
    with zipfile.ZipFile(buf,'w') as z:
        for name,content in sorted(data.items()): z.writestr(zipfile.ZipInfo(name,(2026,12,9,0,0,0)),content)
        z.writestr(zipfile.ZipInfo('HOTFIX-README.txt',(2026,12,9,0,0,0)), 'worldsmith by worldsmithh. GPL-3.0-or-later. https://github.com/worldsmithh/WorldSmithTrainerVI/blob/main/NOTICE.md\n')
    output=buf.getvalue()
    if digest(output)!=ZIP_HASH: raise ValueError('Output SHA256 mismatch')
    a.zip.write_bytes(output)
    print('ZIP SHA256:',digest(output))
if __name__=='__main__': main()
