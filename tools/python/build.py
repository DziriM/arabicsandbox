import json, re, collections, itertools, unicodedata, sys
# Équivalent Python de RootsBuilder (C#). Usage : python build.py  (depuis n'importe où dans le projet)
import os
ICI=os.path.dirname(os.path.abspath(__file__)); RACINE=os.path.normpath(os.path.join(ICI,'..','..'))
RAW=os.path.join(RACINE,'data','raw','quran-morphology.txt')
MOULES=json.load(open(os.path.join(RACINE,'data','moules.json'),encoding='utf-8'))
SENS={}; RSENS={}; ORDER=[]
for bloc in json.load(open(os.path.join(RACINE,'data','sens-fr.json'),encoding='utf-8'))['racines']:
    RSENS[bloc['racine']]=bloc['sens']; ORDER.append(bloc['racine'])
    for e in bloc['lemmes']:
        SENS[(bloc['racine'],unicodedata.normalize('NFC',e['lemme']))]=('-' if e.get('masquer') else e['sens'], unicodedata.normalize('NFC',e['forme']) if e.get('forme') else None)
FATHA,DAMMA,KASRA,SUK,SH='َ','ُ','ِ','ْ','ّ'
SHORT=FATHA+DAMMA+KASRA
MARKS=set('ًٌٍَُِّْٰٕٓٔۡۢۥۦۭٖ۪ۣ۟۠۫۬ۨۖۗۘۙۚۛۜ')
def key(w):
    w=unicodedata.normalize('NFC',w)
    w=w.replace('ـ','').replace(SUK,'').replace('ۡ','')
    for t in 'ًٌٍ': w=w.replace(t,'')
    w=w.replace('ٰ','ا').replace('ٱ','ا')
    w=re.sub('(['+SHORT+'])'+SH, SH+r'\1', w)       # shadda avant voyelle
    w=re.sub(FATHA+'(?='+SH+'?ا)','',w)              # fatha devant alif
    w=re.sub('^ا['+SHORT+']','ا',w)                  # voyelle sur alif initial
    w=re.sub('['+SHORT+']$','',w)                    # voyelle finale
    return w
MKEY={}
for mo in MOULES:
    for wz in [mo['wazn']]+mo['alt']:
        MKEY.setdefault((key(wz),mo['pos']),mo['id'])
MBYID={m['id']:m for m in MOULES}
HAMZA='ءأإؤئ'
def letters(w): return [(i,c) for i,c in enumerate(w) if c not in MARKS]
def rootmatch(c,r):
    if r in 'أء': return c in HAMZA or c=='ا'
    return c==r
def wazn_candidates(lemma, root):
    if len(root)!=3: return []
    L=letters(lemma); out=[]
    for combo in itertools.combinations(range(len(L)),3):
        if all(rootmatch(L[combo[k]][1],root[k]) for k in range(3)):
            w=list(lemma)
            for k,ch in zip(combo,'فعل'): w[L[k][0]]=ch
            out.append((sum(combo),''.join(w),[L[k][0] for k in combo]))
    out.sort(key=lambda x:-x[0])
    return [(w,ri) for _,w,ri in out]
def find_moule(wz,pos):
    k=key(wz); mid=MKEY.get((k,pos))
    if mid: return mid,False
    if k.endswith('ة'):
        mid=MKEY.get((re.sub('['+SHORT+']?ة$','',k),pos))
        if mid: return mid,True
    return None,False
def classify(lemma,root,pos,vf,tags):
    cands=wazn_candidates(lemma,root)
    wazn=None; mid=None; fem=False; ri=None
    for c,pr in cands:
        mm,f=find_moule(c,pos)
        if mm: wazn,mid,fem,ri=c,mm,f,pr; break
    if wazn is None and cands: wazn,ri=cands[0]
    # tags priment pour les formes dérivées
    n=int(vf) if vf else 0
    tagmid=None
    if pos=='V' and n: tagmid='v%d'%n
    elif 'ACT_PCPL' in tags and n: tagmid='pa%d'%n
    elif 'PASS_PCPL' in tags and n: tagmid='pp%d'%n
    elif 'VN' in tags and n>=2:
        opts=[m['id'] for m in MOULES if m['type']=="nom d'action" and m['forme']==n]
        tagmid = mid if mid in opts else (opts[0] if opts else None)
    if tagmid and tagmid in MBYID and tagmid!=mid:
        if not (mid and MBYID[mid]['forme']==n and MBYID[mid]['type']==MBYID[tagmid]['type']):
            mid=tagmid; fem = fem or lemma.endswith('ة') and not MBYID[tagmid]['wazn'].endswith('ة')
    return wazn,mid,fem,ri
# ---- lecture corpus
lem=collections.OrderedDict(); verses=collections.OrderedDict(); formes={}
HARA=re.compile('[\u064B-\u0652\u0670\u0653-\u0655\u06E1\u06DF\u06E0\u06E2-\u06ED\u0656]')
def normal(x):
    x=HARA.sub('',x.replace('\u0670','ا'))
    for a,b in (('ٱ','ا'),('أ','ا'),('إ','ا'),('آ','ا'),('ى','ي'),('ة','ه'),('\u0640','')): x=x.replace(a,b)
    return x
for line in open(RAW,encoding='utf-8'):
    loc,form,pos,feat=line.rstrip('\n').split('\t')
    s,v,w,seg=loc.split(':'); ref=f'{s}:{v}'; wi=int(w)-1
    words=verses.setdefault(ref,[])
    while len(words)<=wi: words.append('')
    words[wi]+=unicodedata.normalize('NFC',form)
    f=feat.split('|')
    root=next((x[5:] for x in f if x.startswith('ROOT:')),None)
    L=next((unicodedata.normalize('NFC',x[4:]) for x in f if x.startswith('LEM:')),None)
    if not root or not L: continue
    vf=next((x[3:] for x in f if x.startswith('VF:')),'')
    tags=[x for x in f if x in('ACT_PCPL','PASS_PCPL','VN','PN','ADJ')]
    k2=normal(unicodedata.normalize('NFC',form)); fl=formes.setdefault(k2,[])
    if [root,L] not in fl: fl.append([root,L])
    e=lem.setdefault((root,L),{'root':root,'lem':L,'pos':pos,'vf':vf,'tags':set(),'occ':[]})
    e['tags'].update(tags)
    if not e['vf'] and vf: e['vf']=vf
    if not e['occ'] or e['occ'][-1]!=(ref,wi): e['occ'].append((ref,wi))
used_verses=set(); racines=[]; autres={}
stats=collections.Counter(); unmatched=[]
for r in ORDER:
    items=[e for e in lem.values() if e['root']==r]
    lst=[]
    for e in sorted(items,key=lambda e:-len(e['occ'])):
        s=SENS.get((r,e['lem']))
        if s is None: print('SANS SENS',r,e['lem'],file=sys.stderr); s=('',None)
        if s[0]=='-': continue
        canon=s[1] or e['lem']
        wazn,mid,fem,ri=classify(canon,r,e['pos'],e['vf'],e['tags'])
        stats['ok' if mid else 'non']+=1
        if not mid: unmatched.append((r,canon,wazn,e['pos'],e['vf'],sorted(e['tags'])))
        occ=e['occ']
        byv=sorted({o[0]:o for o in occ}.values(), key=lambda o:(len(verses[o[0]]), [int(x) for x in o[0].split(':')]))
        ex=[list(o) for o in byv[:3]]
        used_verses.update(o[0] for o in ex)
        lst.append({'l':canon,'c':e['lem'] if canon!=e['lem'] else None,'s':s[0],'p':e['pos'],'f':int(e['vf'] or 0),
                    't':sorted(e['tags']),'n':len(occ),'w':wazn,'ri':ri,'m':mid,'fem':fem,'ex':ex})
    racines.append({'r':r,'sens':RSENS[r],'n':sum(x['n'] for x in lst),'lem':lst})
for (r,L),e in lem.items():
    if r in RSENS: continue
    wazn,mid,fem,ri=classify(L,r,e['pos'],e['vf'],e['tags'])
    autres.setdefault(r,[]).append([L,e['pos'],int(e['vf'] or 0),len(e['occ']),wazn or '',mid or '',ri or []])
data={'moules':MOULES,'racines':racines,'autres':autres,'versets':{k:' '.join(verses[k]) for k in sorted(used_verses,key=lambda x:[int(y) for y in x.split(':')])},
      'formes':{k:';'.join(r+'|'+l for r,l in v) for k,v in formes.items()},
      'source':'Quranic Arabic Corpus v0.4 (corpus.quran.com), version corrigée mustafa0x/quran-morphology, licence GNU GPL'}
txt=json.dumps(data,ensure_ascii=False,separators=(',',':'))
open(os.path.join(RACINE,'data','roots.json'),'w',encoding='utf-8').write(txt)
page=os.path.join(RACINE,'index.html'); t=open(page,encoding='utf-8').read()
a=t.index('/*DATA_START*/')+len('/*DATA_START*/'); b=t.index('/*DATA_END*/')
open(page,'w',encoding='utf-8').write(t[:a]+txt.replace('</','<\\/')+t[b:])
print(stats, 'versets', len(used_verses), 'autres racines', len(autres))
for u in unmatched: print('schème non répertorié :', u[0], u[1], u[2])
