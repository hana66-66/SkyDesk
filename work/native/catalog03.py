"""Build the small wardrobe lookup table from the local manifests. No network."""
from pathlib import Path
import json
here=Path(__file__).resolve().parent
app=here.parents[1]/'outputs/桌上浮游城'
def read(path):
 return json.loads((app/path).read_text(encoding='utf-8-sig'))
wardrobe=read('角色素材/造型与时装/skins-manifest.json')
items=[]
for h in wardrobe:
 hero=read('gtwiki/data/'+h['file'])
 assert hero['id']==h['id']
 assets={v['assetName']:v for v in h['variants']}
 lines=[v['id'] for v in hero['voiceLines'] if any(a.get('texts',{}).get('zhCN') for a in v['lines'])]
 options=[]
 for v in hero['stages']+hero['costumes']:
  stage='label' in v
  key=v.get('asset') or {}
  asset=key.get('key','').removeprefix('character:')
  if stage and not asset:continue
  code=asset if stage else v['code']
  voice='sunyeo_firepower' if code=='sunyeo_fire_power' else code
  if stage and v['label']=='开花':voice=h['id']+'_myth'
  alternate=(h['id'] if stage else voice)+'_myth'
  options.append(dict(label=v['label'] if stage else v['name'],kind='形态' if stage else v['type'],asset=asset,
   path=assets.get(asset,{}).get('dir',''),skin=key.get('skin') or '',code=code,voice=voice if voice in lines else '',
   myth=alternate if alternate in lines and alternate!=voice and (not stage or v['label']=='5星') else ''))
 items.append(dict(hero=h['id'],file=h['file'],items=options))
out=here/'special.json'
out.write_text('[\n'+',\n'.join(json.dumps(i,ensure_ascii=False,separators=(',',':')) for i in items)+'\n]\n',encoding='utf8')
print(len(items),sum(len(i['items']) for i in items),out.stat().st_size)
