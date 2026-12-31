import json,sys,os,hashlib,urllib.request
from concurrent.futures import ThreadPoolExecutor
R=sys.argv[1]
def get(u): 
    return urllib.request.urlopen(urllib.request.Request(u,headers={'User-Agent':'asset-fetch/1.0'}),timeout=300).read()
jobs=[]
def add(e,p): jobs.append((e['url'],e['md5'],os.path.join(R,p)))
def files(a): return a,json.loads(get(f'https://api.polyhaven.com/files/{a}'))
tex={'rocky_trail_02':'2k','brown_mud_03':'2k','forrest_ground_01':'2k','brown_mud_leaves_01':'2k','rock_face_03':'2k','brown_leather':'2k','fabric_leather_02':'2k','denim_fabric':'1k','dirty_carpet':'1k'}
blend=['fir_tree_01','tree_small_02','fir_sapling_medium','grass_medium_01','shrub_04']
gltf=['fern_02','rock_moss_set_01']
with ThreadPoolExecutor(8) as ex: info=dict(ex.map(files,list(tex)+blend+gltf))
for a,r in tex.items():
    for m in ('Diffuse','nor_gl','arm'):
        add(info[a][m][r]['jpg'],f'tex/{a}/{m}.jpg')
for kind,l in (('blend',blend),('gltf',gltf)):
    for a in l:
        e=info[a][kind]['1k'][kind]; add(e,f'{kind}/{a}/{a}.{kind}')
        for p,x in e.get('include',{}).items():
            assert '..' not in p and not p.startswith('/'); add(x,f'{kind}/{a}/{p}')
def dl(j):
    u,m,p=j; os.makedirs(os.path.dirname(p),exist_ok=True); b=get(u)
    ok=hashlib.md5(b).hexdigest()==m
    if ok: open(p,'wb').write(b)
    return ok,p,len(b)
with ThreadPoolExecutor(10) as ex: res=list(ex.map(dl,jobs))
print(len(res),'files',sum(r[2] for r in res)//2**20,'MB; bad:',[r[1] for r in res if not r[0]])
