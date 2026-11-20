"""Generate an animated, illustrative SVG for the proposed workshop test."""

from html import escape
from pathlib import Path

W, H = 1649, 928
parts = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}">',
         '<defs><linearGradient id="bg" x2="1" y2="1"><stop stop-color="#071222"/><stop offset="1" stop-color="#101f38"/></linearGradient>'
         '<linearGradient id="panel" x2="1" y2="1"><stop stop-color="#142940"/><stop offset="1" stop-color="#1d254a"/></linearGradient>'
         '</defs>']

def rect(x, y, w, h, fill, stroke="none", radius=0, sw=1):
    parts.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{radius}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"/>')

def txt(x, y, value, size=13, color="#e9f4ff", weight=400, anchor="start"):
    parts.append(f'<text x="{x}" y="{y}" fill="{color}" font-family="Segoe UI, Arial, sans-serif" font-size="{size}" font-weight="{weight}" text-anchor="{anchor}">{escape(value)}</text>')

def live_txt(x, y, values, size=13, color="#e9f4ff", weight=700, anchor="start", dur=4):
    """Crossfade sample readings; live WPF will animate only on actual RX changes."""
    for i, value in enumerate(values):
        opacities = ";".join("1" if n == i else "0" for n in range(len(values) + 1))
        parts.append(
            f'<text x="{x}" y="{y}" fill="{color}" font-family="Segoe UI, Arial, sans-serif" '
            f'font-size="{size}" font-weight="{weight}" text-anchor="{anchor}" opacity="{1 if i == 0 else 0}">'
            f'{escape(value)}<animate attributeName="opacity" values="{opacities}" '
            f'dur="{dur}s" repeatCount="indefinite"/></text>')

def line(x1, y1, x2, y2, color="#29435d", sw=1):
    parts.append(f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{color}" stroke-width="{sw}"/>')

def bar(x, y, w, value, color, h=5):
    rect(x, y, w, h, "#273e55", radius=h/2)
    widths = [max(2, w*v) for v in (value, min(.95, value*1.12), max(.08, value*.86), value)]
    parts.append(f'<rect x="{x}" y="{y}" width="{widths[0]:.1f}" height="{h}" rx="{h/2}" fill="{color}">'
                 f'<animate attributeName="width" values="{";".join(f"{v:.1f}" for v in widths)}" '
                 'dur="4s" repeatCount="indefinite"/></rect>')

def metric_bar(x, y, w, readings, minimum, maximum, h=5):
    """Animate width and color from an explicit display range."""
    def fraction(reading):
        return max(0.0, min(1.0, (reading-minimum)/(maximum-minimum)))

    def color(reading):
        position = fraction(reading)
        return "#52d5aa" if position < .50 else "#f4bd67" if position < .80 else "#f27776"

    rect(x, y, w, h, "#273e55", radius=h/2)
    values = [*readings, readings[0]]
    widths = ";".join(f"{max(2,w*fraction(v)):.1f}" for v in values)
    fills = ";".join(color(v) for v in values)
    parts.append(f'<rect x="{x}" y="{y}" width="{max(2,w*fraction(values[0])):.1f}" '
                 f'height="{h}" rx="{h/2}" fill="{color(values[0])}">'
                 f'<animate attributeName="width" values="{widths}" dur="4s" repeatCount="indefinite"/>'
                 f'<animate attributeName="fill" values="{fills}" dur="4s" repeatCount="indefinite"/>'
                 '</rect>')

def path(points, color, width=2.2, opacity=1):
    p = " ".join(f"{x},{y}" for x, y in points)
    parts.append(f'<polyline points="{p}" fill="none" stroke="{color}" stroke-width="{width}" opacity="{opacity}" stroke-linecap="round" stroke-linejoin="round"/>')

rect(0, 0, W, H, "url(#bg)")
rect(0, 0, W, 35, "#e8edf5")
txt(17, 24, "LUBA Service Lab  /  ДИНАМИЧЕСКИЙ СТРЕСС ТЕСТ", 13, "#27394b", 600)
rect(0, 35, W, 76, "#0c172b")
rect(11, 46, 300, 53, "#112e45", "#42d7a0", 10)
txt(27, 77, "LUBA 2 AWD 5000  ·  VS92BGP6", 16, "#f1f7ff", 700)
txt(1580, 78, "МАКЕТ  ·  ДАННЫЕ ДЛЯ ПРИМЕРА", 11, "#8eb0cb", 700, "end")
rect(10, 121, 1629, 88, "#101e32", "#24415d", 11)
rect(25, 139, 122, 51, "#fb687b", radius=9)
txt(86, 170, "Отключить", 13, "white", 700, "middle")
rect(161, 139, 205, 51, "#0a1c2b", "#39d6a1", 9)
txt(183, 170, "●  РОБОТ ГОТОВ", 15, "#44dda7", 700)
txt(390, 168, "ᛒ  BLE   ●  WI-FI   ●  BMS   ●  СЕРВИС", 15, "#83d6e7", 600)
txt(1470, 157, "SOC  87%", 17, "#5fdea9", 700)
txt(1470, 181, "24.2 V", 12, "#aac5d8")
rect(10, 220, 278, 696, "#111d30", "#29455e", 12)
txt(33, 254, "☰  МЕНЮ", 14, "#e9f3ff", 700)
for y, s in [(302,"Главный экран"),(348,"Электроника"),(394,"Позиционирование"),(440,"История ошибок"),(504,"Комплексные тесты"),(550,"Стресс тест"),(596,"Тест зарядки"),(642,"Тест разрядки")]:
    if s == "Стресс тест": rect(22, y-26, 254, 37, "#1d6c60", radius=8)
    txt(36, y, s, 15, "#eaf6ff", 700 if s == "Стресс тест" else 500)

# Controls and overall test progress.
rect(305, 220, 1328, 112, "url(#panel)", "#3b6380", 12)
txt(323, 249, "АДАПТИВНЫЙ СТРЕСС ТЕСТ  ·  ДИНАМИЧЕСКАЯ НАГРУЗКА", 19, "#79d5f4", 800)
txt(323, 272, "Разгон / торможение   ·   скачки скорости   ·   повторные пуски   ·   совместная нагрузка   ·   выносливость", 12, "#a9c5d8")
rect(323, 283, 89, 31, "#132d40", "#4a748f", 6)
txt(335, 304, "Время", 12, "#bcd2e0", 600)
rect(417, 283, 86, 31, "#0a1b30", "#5aa2be", 6)
txt(460, 304, "30 мин", 13, "#f7fbff", 700, "middle")
txt(510, 304, "−   +5   +10   вручную", 12, "#8ecae5")
rect(684, 282, 177, 32, "#39cfa2", radius=7)
txt(773, 304, "▶  ЗАПУСТИТЬ ТЕСТ", 12, "#092338", 800, "middle")
rect(868, 282, 116, 32, "#bf566c", radius=7)
txt(926, 304, "■  СТОП", 12, "white", 800, "middle")
txt(1030, 290, "ЭТАП 2/5 · СКАЧКИ СКОРОСТИ", 12, "#b9daee", 700)
bar(1030, 301, 468, .38, "#43d5aa", 10)
live_txt(1514, 300, ["38%", "41%", "44%"], 15, "#4fe0b0", 800)
live_txt(1613, 315, ["11:24 / 30:00", "12:18 / 30:00", "13:12 / 30:00"], 12, "#e7f0f9", 600, "end")

cards = [(305,340,"КОЛЁСНЫЕ МОТОРЫ","#74d5ee",340),
         (653,340,"НОЖЕВЫЕ МОТОРЫ","#c0a8ff",244),
         (905,340,"ПОДЪЁМ ДЕКИ","#f5c77b",213),
         (1126,340,"ТЕМПЕРАТУРЫ","#ffab7d",507)]
for x,y,title,color,w in cards:
    rect(x,y,w,314,"url(#panel)",color,10,1.4)
    txt(x+13,y+27,title,15,color,800)
    line(x+11,y+39,x+w-11,y+39,"#375571")

wheel_rows=[("ПЕР. ЛЕВЫЙ","0.74 м/с","1.8 А","39°C",.62,.35,.47),
            ("ПЕР. ПРАВЫЙ","0.72 м/с","1.9 А","40°C",.60,.38,.50),
            ("ЗАД. ЛЕВЫЙ","0.73 м/с","1.7 А","38°C",.61,.34,.44),
            ("ЗАД. ПРАВЫЙ","0.71 м/с","2.0 А","41°C",.59,.40,.52)]
for i,(name,speed,amp,temp,sv,av,tv) in enumerate(wheel_rows):
    y=388+i*64
    rect(316,y,318,58,"#0b263a","#294e64",7)
    txt(326,y+17,name,12,"#d9edf8",700)
    live_txt(625,y+17,[speed, f"{float(speed.split()[0])+.08:.2f} м/с", speed],13,"#6edbef",800,"end")
    txt(326,y+38,"СКОРОСТЬ",9,"#91adbf")
    metric_bar(391,y+33,64,[float(speed.split()[0]),float(speed.split()[0])+.08,float(speed.split()[0])],0,1.2,5)
    live_txt(465,y+38,[amp, f"{float(amp.split()[0])+.2:.1f} А", amp],10,"#dfeefa",700)
    metric_bar(499,y+33,47,[float(amp.split()[0]),float(amp.split()[0])+.2,float(amp.split()[0])],0,5,5)
    live_txt(556,y+38,[temp, f"{int(temp[:-2])+1}°C", temp],10,"#dfeefa",700)
    metric_bar(589,y+33,34,[int(temp[:-2]),int(temp[:-2])+1,int(temp[:-2])],20,50,5)

for i,(name,rpm,amp,temp,sv,av,tv) in enumerate([
    ("ЛЕВЫЙ НОЖ","3180 RPM","3.2 А","43°C",.72,.48,.53),
    ("ПРАВЫЙ НОЖ","3150 RPM","3.0 А","42°C",.70,.45,.51)]):
    y=388+i*126
    rect(664,y,222,114,"#0b263a","#365478",7)
    txt(675,y+21,name,13,"#e4d9ff",700)
    live_txt(875,y+21,[rpm, f"{int(rpm.split()[0])+90} RPM", rpm],12,"#d0b6ff",800,"end")
    for j,(label,value,v,color) in enumerate([("ОБОРОТЫ",rpm,sv,"#ba9cff"),("ТОК",amp,av,"#50d6a6"),("ТЕМП.",temp,tv,"#efa873")]):
        yy=y+42+j*22
        txt(675,yy,label,9,"#9bb9c8")
        reading = int(value.split()[0]) if j == 0 else float(value.split()[0]) if j == 1 else int(value[:-2])
        change = 90 if j == 0 else .2 if j == 1 else 1
        low, high = ((0,4000) if j == 0 else (0,8) if j == 1 else (20,50))
        metric_bar(733,yy-5,79,[reading,reading+change,reading],low,high,6)
        variant = (f"{int(value.split()[0])+90} RPM" if j == 0 else
                   f"{float(value.split()[0])+.2:.1f} А" if j == 1 else
                   f"{int(value[:-2])+1}°C")
        if j != 0:
            live_txt(875,yy,[value,variant,value],11,"#edf7fb",700,"end")

rect(917,389,189,251,"#0b263a","#5b6075",8)
txt(1035,415,"ФАКТ",11,"#9bb7c8",700,"middle")
line(969,431,969,610,"#6d8da4",3)
for height in (70, 60, 50, 40, 30, 25):
    yy = 431 + (70-height)/45*179
    line(960,yy,981,yy,"#81a7bb",2)
    txt(950,yy+4,str(height),11,"#a7c4d6",700,"end")
parts.append('<g>')
live_txt(1037,500,["47 мм","50 мм","53 мм"],24,"#f6d493",800,"middle")
rect(982,514,107,11,"#f0c277",radius=5)
parts.append('<animateTransform attributeName="transform" type="translate" '
             'values="0 0;0 -12;0 -24;0 0" dur="4s" repeatCount="indefinite"/></g>')
txt(1036,625,"мм",10,"#7f9eb3",600,"middle")

temps=[("CPU", "51°C",.68),("IMU", "35°C",.47),("БАТАРЕЯ", "30°C",.40),
       ("BQ", "33°C",.44),("MOS", "37°C",.49),("CELL T1", "29°C",.39),("CELL T2", "31°C",.41)]
for i,(name,val,v) in enumerate(temps):
    x=1139+(i//4)*243; y=390+(i%4)*61
    rect(x,y,228,54,"#0b263a","#375275",6)
    txt(x+10,y+18,name,11,"#b9d5e7",700)
    live_txt(x+218,y+18,[val,f"{int(val[:-2])+1}°C",val],12,"#ffd0aa",800,"end")
    metric_bar(x+10,y+34,208,[int(val[:-2]),int(val[:-2])+1,int(val[:-2])],20,50,7)

# Two compact comparison plots.
for x,title,w in [(305,"ТОКИ · BMS И КАЖДЫЙ МОТОР",653),(966,"ТЕМПЕРАТУРЫ · ВСЕ ДАТЧИКИ",667)]:
    rect(x,662,w,254,"#101e32","#375d7a",10)
    txt(x+14,690,title,15,"#d5edfb",800)
    for y in [727,765,803,841,879]: line(x+40,y,x+w-14,y,"#284159")
    for xx in range(x+40,x+w-8,100): line(xx,716,xx,882,"#1d354c")
    txt(x+43,904,"0",10,"#8baabd"); txt(x+w-15,904,"30 мин",10,"#8baabd",500,"end")
for x,unit,labels in [(305,"A",(20,15,10,5,0)),(966,"°C",(80,65,50,35,20))]:
    txt(x+13,716,unit,11,"#b7d4e7",800)
    for yy,value in zip((727,765,803,841,879),labels):
        txt(x+35,yy+4,str(value),10,"#a9c5d8",600,"end")
        line(x+37,yy,x+43,yy,"#6e96b0",1.5)

current_colors=["#69e3af","#69d9ef","#a2e5f5","#508eeb","#78aaf0","#c0a3ff","#ec9fff"]
for j,c in enumerate(current_colors):
    x=321+(j%4)*153;y=707+(j//4)*15
    rect(x,y-7,8,8,c,radius=2);txt(x+12,y,"BMS" if j==0 else ["ПЛ","ПП","ЗЛ","ЗП","НОЖ Л","НОЖ П"][j-1],10,"#a9c7d7")

base=[(348,830),(389,824),(433,815),(479,831),(524,804),(568,810),(615,792),(661,813),(708,805),(751,787),(798,794),(843,777),(893,788),(936,768)]
for j,c in enumerate(current_colors):
    path([(x,y+(-29 if j==0 else j*9-6)+((i+j)%3-1)*3) for i,(x,y) in enumerate(base)],c,2 if j else 3,.85)

temp_colors=["#ff947d","#ffd188","#efaa6e","#b1baff","#f97ab5","#72d9ef","#64b0e8"]
for j,c in enumerate(temp_colors):
    x=982+(j%4)*158;y=707+(j//4)*15
    rect(x,y-7,8,8,c,radius=2);txt(x+12,y,["CPU","IMU","БАТ","BQ","MOS","T1","T2"][j],10,"#a9c7d7")
for j,c in enumerate(temp_colors):
    path([(1009+i*44,853-j*10-i*(1.6 if j==0 else .5)+((i+j)%3-1)*2) for i in range(14)],c,2,.90)

parts.append('</svg>')
Path(__file__).with_suffix('.svg').write_text('\n'.join(parts), encoding='utf-8')
