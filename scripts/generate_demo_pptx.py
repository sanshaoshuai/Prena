import os
import re
import zipfile
from xml.sax.saxutils import escape

ROOT = r"D:\projects\prena"
TEMPLATES_TS = os.path.join(ROOT, "client", "src", "templates.ts")
OUT_PPTX = os.path.join(ROOT, "demo", "轻呈_3D测试课件.pptx")

# Extract the first two HTML templates directly from src/templates.ts
with open(TEMPLATES_TS, "r", encoding="utf-8") as f:
    ts_src = f.read()

html_matches = re.findall(r"html:\s*`([\s\S]*?)`", ts_src)
assert len(html_matches) >= 2, "Failed to extract HTML templates from templates.ts"

math_html = "<!--prena:title=正方体动态截面-->\n" + html_matches[0]
physics_html = "<!--prena:title=带电粒子磁场螺旋运动-->\n" + html_matches[1]

# 16:9 widescreen slide in EMU (10 in x 5.625 in -> 12192000 x 6858000 EMU = 960pt x 540pt)
SLIDE_W = 12192000
SLIDE_H = 6858000

def make_text_shape(shape_id, name, x, y, cx, cy, lines, font_size=2400, color="F8FAFC", bold=False, fill_hex=None, border_hex=None, alt_text=""):
    fill_xml = f'<a:solidFill><a:srgbClr val="{fill_hex}"/></a:solidFill>' if fill_hex else '<a:noFill/>'
    ln_xml = f'<a:ln w="25400"><a:solidFill><a:srgbClr val="{border_hex}"/></a:solidFill></a:ln>' if border_hex else '<a:ln><a:noFill/></a:ln>'
    b_attr = ' b="1"' if bold else ''
    paras = []
    for line in lines:
        paras.append(
            f'<a:p><a:r><a:rPr lang="zh-CN" sz="{font_size}"{b_attr} dirty="0">'
            f'<a:solidFill><a:srgbClr val="{color}"/></a:solidFill>'
            f'<a:latin typeface="Microsoft YaHei"/><a:ea typeface="Microsoft YaHei"/>'
            f'</a:rPr><a:t>{escape(line)}</a:t></a:r></a:p>'
        )
    descr_attr = f' descr="{escape(alt_text, {chr(34): "&quot;", chr(10): "&#10;", chr(13): "&#13;"})}"' if alt_text else ''
    return f'''<p:sp>
  <p:nvSpPr>
    <p:cNvPr id="{shape_id}" name="{escape(name)}"{descr_attr}/>
    <p:cNvSpPr/>
    <p:nvPr/>
  </p:nvSpPr>
  <p:spPr>
    <a:xfrm><a:off x="{x}" y="{y}"/><a:ext cx="{cx}" cy="{cy}"/></a:xfrm>
    <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
    {fill_xml}
    {ln_xml}
  </p:spPr>
  <p:txBody>
    <a:bodyPr wrap="square" anchor="ctr" lIns="182880" tIns="137160" rIns="182880" bIns="137160"/>
    <a:lstStyle/>
    {''.join(paras)}
  </p:txBody>
</p:sp>'''

def wrap_slide(shapes_xml, bg_hex="0F172A"):
    return f'''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<p:sld xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
       xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"
       xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">
  <p:cSld>
    <p:bg><p:bgPr><a:solidFill><a:srgbClr val="{bg_hex}"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>
    <p:spTree>
      <p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
      <p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>
      {shapes_xml}
    </p:spTree>
  </p:cSld>
  <p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>
</p:sld>'''

slide1 = wrap_slide(
    make_text_shape(2, "Title", 900000, 1600000, 10400000, 1400000,
        ["轻呈（Prena）· 3D 交互测试课件"], font_size=4400, color="2DD4BF", bold=True) +
    make_text_shape(3, "Subtitle", 900000, 3100000, 10400000, 2200000,
        [
            "测试步骤：",
            "1. 安装「轻呈PPT插件」（或启动「轻呈客户端」）",
            "2. 在 PowerPoint 或 WPS 中按 F5 进入全屏放映",
            "3. 翻到第 2 页和第 4 页，右侧区域会自动激活可拖拽的 3D 交互画面！"
        ], font_size=2200, color="E2E8F0")
)

slide2 = wrap_slide(
    make_text_shape(2, "LeftTitle", 550000, 550000, 4100000, 900000,
        ["数学 · 立体几何", "正方体动态截面"], font_size=3000, color="2DD4BF", bold=True) +
    make_text_shape(3, "LeftDesc", 550000, 1750000, 4100000, 4200000,
        [
            "• 鼠标左键拖拽可 360° 旋转正方体",
            "• 拖动底部滑块移动截面 x + y + z = d",
            "• 观察截面从正三角形 → 六边形 → 正三角形的变化",
            "• 右上角悬浮按钮支持一键全屏放大",
            "• 交互后按键盘右方向键或翻页笔即可翻下一页"
        ], font_size=1800, color="CBD5E1") +
    make_text_shape(4, "MathPrenaBox", 4950000, 650000, 6700000, 5550000,
        ["轻呈 交互课件", "「正方体动态截面」", "", "按 F5 放映时自动激活 3D 交互画面"],
        font_size=2000, color="F8FAFC", fill_hex="1E293B", border_hex="2DD4BF", alt_text=math_html)
)

slide3 = wrap_slide(
    make_text_shape(2, "Title3", 900000, 2100000, 10400000, 1200000,
        ["普通过渡页（状态记忆测试）"], font_size=4000, color="34D399", bold=True) +
    make_text_shape(3, "Sub3", 900000, 3400000, 10400000, 1800000,
        [
            "• 翻到这一页时，第 2 页的 3D 交互框会自动隐藏",
            "• 现在按左方向键退回第 2 页，正方体会保持你刚才旋转的角度与截面位置！",
            "• 按右方向键前往第 4 页体验物理 3D 交互"
        ], font_size=2100, color="E2E8F0")
)

slide4 = wrap_slide(
    make_text_shape(2, "LeftTitle4", 550000, 550000, 4100000, 900000,
        ["物理 · 电磁学", "带电粒子磁场螺旋运动"], font_size=2800, color="F472B6", bold=True) +
    make_text_shape(3, "LeftDesc4", 550000, 1750000, 4100000, 4200000,
        [
            "• 匀强磁场方向沿 X 轴正方向",
            "• 实时调节磁感应强度 B 与入射倾角 θ",
            "• 动态观察回旋半径 R 与螺距 h 的变化",
            "• 100% 纯离线运行，断网教室同样流畅"
        ], font_size=1800, color="CBD5E1") +
    make_text_shape(4, "PhysicsPrenaBox", 4950000, 650000, 6700000, 5550000,
        ["轻呈 交互课件", "「带电粒子磁场螺旋运动」", "", "按 F5 放映时自动激活 3D 交互画面"],
        font_size=2000, color="F8FAFC", fill_hex="1E293B", border_hex="F472B6", alt_text=physics_html)
)

slides = [slide1, slide2, slide3, slide4]

content_types = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
  <Default Extension="xml" ContentType="application/xml"/>
  <Override PartName="/ppt/presentation.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml"/>
  <Override PartName="/ppt/slideMasters/slideMaster1.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml"/>
  <Override PartName="/ppt/slideLayouts/slideLayout1.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml"/>
  <Override PartName="/ppt/theme/theme1.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/>
''' + ''.join(
    f'  <Override PartName="/ppt/slides/slide{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slide+xml"/>\n'
    for i in range(1, len(slides) + 1)
) + '</Types>'

root_rels = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="ppt/presentation.xml"/>
</Relationships>'''

pres_xml = f'''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<p:presentation xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
                xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"
                xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">
  <p:sldMasterIdLst><p:sldMasterId id="2147483648" r:id="rId1"/></p:sldMasterIdLst>
  <p:sldIdLst>
    {''.join(f'<p:sldId id="{256 + i}" r:id="rId{i + 1}"/>' for i in range(1, len(slides) + 1))}
  </p:sldIdLst>
  <p:sldSz cx="{SLIDE_W}" cy="{SLIDE_H}"/>
  <p:notesSz cx="{SLIDE_H}" cy="{SLIDE_W}"/>
</p:presentation>'''

pres_rels = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster" Target="slideMasters/slideMaster1.xml"/>
''' + ''.join(
    f'  <Relationship Id="rId{i + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide{i}.xml"/>\n'
    for i in range(1, len(slides) + 1)
) + '</Relationships>'

slide_rels = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout1.xml"/>
</Relationships>'''

slide_layout = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<p:sldLayout xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
             xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"
             xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" type="blank">
  <p:cSld name="Blank">
    <p:spTree>
      <p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
      <p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>
    </p:spTree>
  </p:cSld>
  <p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>
</p:sldLayout>'''

slide_layout_rels = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster" Target="../slideMasters/slideMaster1.xml"/>
</Relationships>'''

slide_master = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<p:sldMaster xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
             xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"
             xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">
  <p:cSld>
    <p:spTree>
      <p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
      <p:grpSpPr><a:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>
    </p:spTree>
  </p:cSld>
  <p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/>
  <p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rId1"/></p:sldLayoutIdLst>
</p:sldMaster>'''

slide_master_rels = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout1.xml"/>
  <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme" Target="../theme/theme1.xml"/>
</Relationships>'''

theme_xml = '''<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="PrenaTheme">
  <a:themeElements>
    <a:clrScheme name="Prena">
      <a:dk1><a:srgbClr val="0F172A"/></a:dk1><a:lt1><a:srgbClr val="FFFFFF"/></a:lt1>
      <a:dk2><a:srgbClr val="1E293B"/></a:dk2><a:lt2><a:srgbClr val="F8FAFC"/></a:lt2>
      <a:accent1><a:srgbClr val="2DD4BF"/></a:accent1><a:accent2><a:srgbClr val="F472B6"/></a:accent2>
      <a:accent3><a:srgbClr val="34D399"/></a:accent3><a:accent4><a:srgbClr val="FACC15"/></a:accent4>
      <a:accent5><a:srgbClr val="818CF8"/></a:accent5><a:accent6><a:srgbClr val="FB923C"/></a:accent6>
      <a:hlink><a:srgbClr val="2DD4BF"/></a:hlink><a:folHlink><a:srgbClr val="94A3B8"/></a:folHlink>
    </a:clrScheme>
    <a:fontScheme name="PrenaFonts">
      <a:majorFont><a:latin typeface="Microsoft YaHei"/><a:ea typeface="Microsoft YaHei"/><a:cs typeface=""/></a:majorFont>
      <a:minorFont><a:latin typeface="Microsoft YaHei"/><a:ea typeface="Microsoft YaHei"/><a:cs typeface=""/></a:minorFont>
    </a:fontScheme>
    <a:fmtScheme name="PrenaFmt">
      <a:fillStyleLst><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:fillStyleLst>
      <a:lnStyleLst><a:ln w="9525"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln><a:ln w="9525"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln><a:ln w="9525"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln></a:lnStyleLst>
      <a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>
      <a:bgFillStyleLst><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:bgFillStyleLst>
    </a:fmtScheme>
  </a:themeElements>
</a:theme>'''

os.makedirs(os.path.dirname(OUT_PPTX), exist_ok=True)
with zipfile.ZipFile(OUT_PPTX, "w", zipfile.ZIP_DEFLATED) as zf:
    zf.writestr("[Content_Types].xml", content_types)
    zf.writestr("_rels/.rels", root_rels)
    zf.writestr("ppt/presentation.xml", pres_xml)
    zf.writestr("ppt/_rels/presentation.xml.rels", pres_rels)
    zf.writestr("ppt/slideMasters/slideMaster1.xml", slide_master)
    zf.writestr("ppt/slideMasters/_rels/slideMaster1.xml.rels", slide_master_rels)
    zf.writestr("ppt/slideLayouts/slideLayout1.xml", slide_layout)
    zf.writestr("ppt/slideLayouts/_rels/slideLayout1.xml.rels", slide_layout_rels)
    zf.writestr("ppt/theme/theme1.xml", theme_xml)
    for i, s_xml in enumerate(slides, start=1):
        zf.writestr(f"ppt/slides/slide{i}.xml", s_xml)
        zf.writestr(f"ppt/slides/_rels/slide{i}.xml.rels", slide_rels)

print(f"Generated: {OUT_PPTX} ({os.path.getsize(OUT_PPTX)} bytes)")
