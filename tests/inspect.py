from pathlib import Path
import re,struct,collections
for p in Path('models').rglob('*.gguf'):
 f=p.open('rb')
 def read(fmt):return struct.unpack('<'+fmt,f.read(struct.calcsize('<'+fmt)))[0]
 def string():return f.read(read('Q')).decode()
 def val(t):
  if t==8:return string()
  if t==9:
   u,n=read('I'),read('Q')
   for _ in range(n):val(u)
   return n
  return read('BbHhIif?xxQqd'[t])
 assert f.read(4)==b'GGUF'
 version,nt,nk=read('I'),read('Q'),read('Q')
 d={string():val(read('I')) for _ in range(nk)}
 kinds=collections.Counter()
 for _ in range(nt):
  name=string()
  f.read(read('I')*8)
  kinds[read('I')]+=1
  read('Q')
 print(p.name,version,dict(kinds),{k:v for k,v in d.items() if re.search(r'architecture|file_type|tokenizer.ggml.(model|pre|tokens)$|projector_type|has_.*encoder|context_length|embedding_length|audio.*rate|pooling_type',k)},str(d.get('tokenizer.chat_template',''))[:70])
