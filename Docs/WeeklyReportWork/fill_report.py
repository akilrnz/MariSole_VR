from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
from lxml import etree as E
from copy import deepcopy
import hashlib,textwrap,json
from docx import Document
from docx.shared import Inches
root=Path(r'C:/Users/admin/MariSole_VR1'); work=root/'Docs/WeeklyReportWork';work.mkdir(exist_ok=True)
ref=Path(r'C:/Users/admin/Downloads/Weekly Accomplishment Report-Template.docx')
W='http://schemas.openxmlformats.org/wordprocessingml/2006/main';R='http://schemas.openxmlformats.org/officeDocument/2006/relationships';ns={'w':W}
def q(s):return '{'+W+'}'+s
with ZipFile(ref) as z:parts={n:z.read(n) for n in z.namelist()}
r=E.fromstring(parts['word/document.xml']);body=r.find(q('body'));tables=body.findall(q('tbl'));tp=tables[1].xpath('.//w:p',namespaces=ns)
def fill(p,text):
 ts=p.xpath('.//w:t',namespaces=ns)
 if ts:
  ts[0].text=text
  for t in ts[1:]:t.text=''
 else:
  run=p.find(q('r'))
  if run is None:run=E.SubElement(p,q('r'))
  # Retain the paragraph's Arial Narrow 12-point answer formatting.
  if run.find(q('rPr')) is None:
   rp=p.find('./'+q('pPr')+'/'+q('rPr'))
   if rp is not None:run.insert(0,deepcopy(rp))
  E.SubElement(run,q('t')).text=text
fill(tables[0].xpath('.//w:p',namespaces=ns)[0],'Name: Bangate, Gemil Bryle B.')
fill(tp[0],'Title: MariSole VR')
items=[
'1. I finalized the puzzle plan for MariSole VR and created the UI panels for the game.',
'2. I implemented the 50/50 scoring for the final assessment, giving equal weight to workflow performance and completion time.',
'3. I added background music to the workshop, main menu, and tutorial scenes.',
'4. I tested the updated VR gameplay for cutting, stitching, bonding and gluing, lasting, and finishing.',
'5. I completed the splash screen for the game.',
'6. I added controller guides to the tutorial to help players understand the VR controls.',
'7. I added sound effects for the scissors, bonding and gluing interactions, brush, wiping cloth, and stitching.'
]
lines=[]
for item in items:
 lines.extend(textwrap.wrap(item,width=101,subsequent_indent='   '));lines.append('')
assert len(lines)<=22,len(lines)
for p,txt in zip(tp[9:],lines):fill(p,txt)
# The unchanged template's second page contains the proof heading and one empty paragraph.
blank=body.findall(q('p'))[-1];pattern=deepcopy(blank)
def para(text):
 p=deepcopy(pattern);fill(p,text);return p
fill(blank,'Existing project screenshots: splash/intro screen (left) and tutorial UI panel (right).')
d=Document();p=d.add_paragraph();p.add_run().add_picture(str(root/'Captures/Intro/intro-final.png'),width=Inches(3.10));p.add_run().add_picture(str(root/'Assets/TutorialSystem/Previews/MariSole_Tutorial_Final_QA.png'),width=Inches(3.10));d.save(work/'image-carrier.docx')
rels=E.fromstring(parts['word/_rels/document.xml.rels']);REL='http://schemas.openxmlformats.org/package/2006/relationships';CT='http://schemas.openxmlformats.org/package/2006/content-types';cts=E.fromstring(parts['[Content_Types].xml'])
with ZipFile(work/'image-carrier.docx') as z:
 carrier=E.fromstring(z.read('word/document.xml'));cp=carrier.find('.//'+q('p'));cr=E.fromstring(z.read('word/_rels/document.xml.rels'))
 for i,blip in enumerate(cp.xpath('.//*[local-name()="blip"]')):
  old=blip.get('{'+R+'}embed');link=next(x for x in cr if x.get('Id')==old);target=link.get('Target');new=f'rIdReportProof{i+1}';name=f'media/report-proof-{i+1}.png';parts['word/'+name]=z.read('word/'+target)
  E.SubElement(rels,'{'+REL+'}Relationship',Id=new,Type=link.get('Type'),Target=name);blip.set('{'+R+'}embed',new)
 imagep=deepcopy(pattern)
 for run in list(imagep.findall(q('r'))):imagep.remove(run)
 for run in cp.findall(q('r')):imagep.append(deepcopy(run))
 blank.addnext(imagep)
 if not any(x.get('Extension')=='png' for x in cts):E.SubElement(cts,'{'+CT+'}Default',Extension='png',ContentType='image/png')
texts=[
'Screenshot sources: Captures/Intro/intro-final.png; Assets/TutorialSystem/Previews/MariSole_Tutorial_Final_QA.png.',
'50/50 scoring: Assets/Scripts/WorkshopAssessmentTracker.cs, LockTimedStageScore, line 127: result.rawScore = skipped ? 0f : (workflow + time) * 0.5f. This confirms equal workflow and time contributions before retry rules.',
'Controller guides and music: Assets/Scenes/Tutorial Module.unity contains Controller Guide objects and Tutorial Background Music. Assets/Scenes/Workshop Module.unity contains Workshop Background Music. Controller images are in Assets/TutorialSystem/Controller Guides/.',
'Tool sounds: CuttingManager.cs loads ScissorsSnip; PatternGlueZone.cs plays glue-point sounds; FinishingBoxingWorkflowManager.cs uses ShoeBrushBristles; SewingWorkflowManager.cs creates sewing-machine and accepted-stitch audio. Scripts are in Assets/Scripts/.',
'Puzzle and gameplay support: Assets/Scripts/History/BigShoePuzzleManager.cs implements the puzzle. WorkshopStitchingTestMode.cs and WorkshopBondingTestMode.cs provide gameplay test setup.',
'Evidence scope: These existing screenshots and source files support the features present in the project. They do not independently establish individual authorship or completed headset testing. Main-menu music and a separate wiping-cloth sound were not independently confirmed in this review.'
]
last=imagep
for t in texts:
 p=para(t);last.addnext(p);last=p
parts['word/document.xml']=E.tostring(r,xml_declaration=True,encoding='UTF-8',standalone=True)
parts['word/_rels/document.xml.rels']=E.tostring(rels,xml_declaration=True,encoding='UTF-8',standalone=True)
parts['[Content_Types].xml']=E.tostring(cts,xml_declaration=True,encoding='UTF-8',standalone=True)
out=root/'Docs/Weekly Accomplishment Report - Gemil Bryle B. Bangate.docx'
with ZipFile(out,'w',ZIP_DEFLATED) as z:
 for n,b in parts.items():z.writestr(n,b)
with ZipFile(ref) as z:
 changed=[n for n in z.namelist() if z.read(n)!=parts[n]]
assert set(changed)<= {'word/document.xml','word/_rels/document.xml.rels','[Content_Types].xml'}
(work/'artifact.md').write_text(f'''Reference: {ref}\nSHA-256: {hashlib.sha256(ref.read_bytes()).hexdigest()}\nTwo-page template, one portrait Letter section, 1-inch margins; preserved section XML. Arial Narrow 12-point answer and metadata, original bold headings. Preserve all original paragraph/run properties, tables, borders, styles, numbering, and school heading.\nEditable slots: first table name; second table title; 22 blank answer paragraphs; empty paragraph following proof heading. Unknown academic metadata remains blank. Proof contents may expand beneath existing heading.\nAll package parts preserved byte-for-byte except document.xml, document relationships and content types for two proof images. No template graphics or fields replaced.\nProof sources: existing project screenshots and inspected script/scene files. Authorship and completed VR testing are not inferred from files.\nReference render: template.pdf and template-1.png/template-2.png. Final rendering uses Microsoft Word because bundled LibreOffice is unavailable.\n''',encoding='utf-8')
print(out);print('ANSWER_LINES',len(lines));print('CHANGED_PARTS',changed)
