from PIL import Image, ImageDraw, ImageFont
cases=[]; cur=None
for l in open('/tmp/monster_game/layout.txt',encoding='utf-8'):
    p=l.strip().split('|')
    if p[0]=='CASE': cur={'name':p[1],'r':float(p[2]),'cells':[]}; cases.append(cur)
    elif p[0]=='C': x,z=map(float,p[2].split(',')); cur['cells'].append((p[1],x,z,float(p[3]),p[4]=='1',p[5]=='1'))
S=300; W=S*4; H=(S+40)*((len(cases)+3)//4)
img=Image.new('RGB',(W,H),(26,24,34)); d=ImageDraw.Draw(img)
f=ImageFont.truetype('/Users/ld/Documents/ChatGPT/MonsterCity/ArtSource/Fonts/NotoSansSC-Bold.otf',15)
cols={'table':(240,170,90),'west':(120,170,250),'east':(170,230,120),'larm':(110,220,230),'rarm':(230,140,200)}
for i,c in enumerate(cases):
    cx=(i%4)*S+S/2; cy=(i//4)*(S+40)+S*0.72; sc=S/2.9
    T=lambda x,z:(cx+x*sc, cy-z*sc)
    r=c['r'] if c['r']>0 else None
    if r: d.ellipse([T(-r,r)[0],T(-r,r)[1],T(r,-r)[0],T(r,-r)[1]],outline=(80,200,220))
    else: d.rectangle([T(-1.3,1.3),T(1.3,-1.3)],outline=(80,200,220))
    for (zid,x,z,cs,wet,road) in c['cells']:
        col=cols.get(zid,(200,200,200))
        if wet: fc=(60,130,230)
        elif road: fc=tuple(int(v*0.45) for v in col)
        else: fc=col
        h=cs/2*sc
        d.rectangle([cx+x*sc-h,cy-z*sc-h,cx+x*sc+h,cy-z*sc+h],fill=fc)
    d.ellipse([T(-0.04,0.04),T(0.04,-0.04)],fill=(255,80,120))
    d.text(((i%4)*S+6,(i//4)*(S+40)+S+6),c['name'],font=f,fill=(230,230,240))
img.save('/tmp/monster_game/shots/inv/layout_top.png')
