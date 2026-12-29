from PIL import Image
from pathlib import Path
import subprocess,re
for n in ['Old','New','Head','Hand','Table']:
 p=Path(n+'.png')
 im=Image.open(p);im.load();im.save(p)
a=Image.new('RGB',(1920,720))
for i,n in enumerate(['Old','New']):a.paste(Image.open(n+'.png'),(960*i,0))
a.save('Comparison.png')
p=Path('sixth.blend')
raw=p.read_bytes()
if raw.startswith(b'BLENDER'):
 subprocess.run(['zstd','-q','-o','scene.zst'],input=raw,check=True)
 Path('scene.zst').replace(p)
assert subprocess.check_output(['zstd','-dc',str(p)])==raw
for data in [raw]+[q.read_bytes() for q in [*Path('.').glob('*.png'),*Path('runtime').glob('*')]]:
 assert not re.search(rb'(?i)/users/|USER_HOME_NAME|/private/|/volumes/|/home/|/var/folders/|ghp_\w{30}|sk-[\w-]{24}|BEGIN [A-Z ]*PRIVATE KEY',data)
