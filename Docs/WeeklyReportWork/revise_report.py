from pathlib import Path
from zipfile import ZipFile,ZIP_DEFLATED
from lxml import etree as E
from copy import deepcopy
from docx import Document
from docx.shared import Inches
import hashlib
base=Path(r'C:/Users/admin/MariSole_VR1');work=base/'Docs/WeeklyReportWork';ref=Path(r'C:/Users/admin/Downloads/Copy of Weekly Accomplishment Report-Template.docx')
W='http://schemas.openxmlformats.org/wordprocessingml/2006/main'; R='http://schemas.openxmlformats.org/officeDocument/2006/relationships';ns={'w':W};q=lambda s:'{'+W+'}'+s
with ZipFile(ref) as z:parts={n:z.read(n) for n in z.namelist()}
r=E.fromstring(parts['word/document.xml']);body=r.find(q('body'));tabs=body.findall(q('tbl'));ps=tabs[1].xpath('.//w:p',namespaces=ns)
def fill(p,text):
 ts=p.xpath('.//w:t',namespaces=ns)
 if ts:
  ts[0].text=text
  for t in ts[1:]:t.text=''
 else:
  rr=p.find(q('r'))
  if rr is None:rr=E.SubElement(p,q('r'))
  E.SubElement(rr,q('t')).text=text
head=deepcopy(ps[11]);bullet=deepcopy(ps[12]);plain=deepcopy(ps[9]);parent=ps[10].getparent()
for p in ps[10:]:p.getparent().remove(p)
content=[
('h','Puzzle planning'),('b','I finalized the puzzle plan for MariSole VR, including the intended activity flow and how players would complete the puzzle.'),
('h','UI panels'),('b','I created the UI panels used in the game to present information and guide players through the activities.'),
('h','Final assessment scoring'),('b','I implemented the 50/50 scoring system for the final assessment. Workflow performance and completion time each contribute 50% of the stage score.'),
('h','Background music'),('b','I added background music to the workshop, main menu, and tutorial scenes.'),
('h','Updated VR gameplay testing'),('b','I tested the updated cutting, stitching, bonding and gluing, lasting, and finishing gameplay in our VR game.'),
('h','Splash screen'),('b','I completed the splash screen that introduces MariSole VR before players proceed to the main menu.'),
('h','Tutorial controller guides'),('b','I added controller guides to the tutorial to help players identify the controls used for movement and interaction.'),
('h','Tool and material sound effects'),('b','I added sound effects for the scissors, bonding and gluing interactions, brush, wiping cloth, and stitching to provide audio feedback during gameplay.')]
for kind,text in content:
 p=deepcopy(head if kind=='h' else bullet);fill(p,text);parent.append(p)
# Reuse original proof table and its paragraph/cell designs, replacing the sample content.
table=tabs[2];rows=table.findall(q('tr'));labelpat=deepcopy(rows[0].findall(q('tc'))[0].find(q('p')));proofpat=deepcopy(rows[0].findall(q('tc'))[1].find(q('p')))
for el in list(proofpat):
 if el.tag!=q('pPr'):proofpat.remove(el)
# Build a carrier only for genuine existing project images.
d=Document();pics=[base/'Assets/TutorialSystem/Previews/MariSole_Tutorial_Final_QA.png',base/'Captures/Intro/intro-final.png',base/'Assets/TutorialSystem/Controller Guides/Trigger.png']
for pic in pics:d.add_paragraph().add_run().add_picture(str(pic),width=Inches(4.65 if pic!=pics[2] else 2.4))
d.save(work/'new-carrier.docx')
rels=E.fromstring(parts['word/_rels/document.xml.rels']);REL='http://schemas.openxmlformats.org/package/2006/relationships';newpics=[]
with ZipFile(work/'new-carrier.docx') as z:
 cr=E.fromstring(z.read('word/_rels/document.xml.rels'));doc=E.fromstring(z.read('word/document.xml'))
 for i,p in enumerate(doc.xpath('//w:body/w:p',namespaces=ns)):
  p=deepcopy(p)
  for b in p.xpath('.//*[local-name()="blip"]'):
   old=b.get('{'+R+'}embed');link=next(x for x in cr if x.get('Id')==old);rid=f'rIdBangateProof{i+1}';name=f'media/bangate-proof-{i+1}.png';parts['word/'+name]=z.read('word/'+link.get('Target'));E.SubElement(rels,'{'+REL+'}Relationship',Id=rid,Type=link.get('Type'),Target=name);b.set('{'+R+'}embed',rid)
  newpics.append(p)
# Existing Big Shoe Puzzle screenshot in the supplied sample.
puzzle=deepcopy(rows[3].findall(q('tc'))[1].find(q('p')))
for inline in puzzle.xpath('.//*[local-name()="inline"]'):
 ext=inline.find('{http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing}extent')
 if ext is not None:
  ratio=int(ext.get('cy'))/int(ext.get('cx'));ext.set('cx',str(int(4.65*914400)));ext.set('cy',str(int(4.65*914400*ratio)))
entries=[
('Puzzle planning',[puzzle],['Existing Big Shoe Puzzle setup screenshot from the supplied sample. Supporting implementation: Assets/Scripts/History/BigShoePuzzleManager.cs.']),
('UI panels and controller guides',[newpics[0],newpics[2]],['Existing tutorial UI preview and Trigger controller-guide image. Sources: Assets/TutorialSystem/Previews/MariSole_Tutorial_Final_QA.png and Assets/TutorialSystem/Controller Guides/Trigger.png.']),
('50/50 assessment scoring',[],['Assets/Scripts/WorkshopAssessmentTracker.cs, line 127:','result.rawScore = skipped ? 0f : (workflow + time) * 0.5f;','The formula gives equal weight to workflow performance and time before retry rules are applied.']),
('Background music',[],['Tutorial Module.unity contains Tutorial Background Music. Workshop Module.unity contains Workshop Background Music. Both scenes are in Assets/Scenes/.','Audio assets include Assets/Audio/Tutorial Audio/Happy Alley.mp3 and Assets/Audio/Workshop Music/Laid Back Guitars.mp3. Main-menu background music was reported by the author but was not independently confirmed in the file review.']),
('Updated gameplay testing',[],['I tested cutting, stitching, bonding and gluing, lasting, and finishing.','Project support includes WorkshopStitchingTestMode.cs and WorkshopBondingTestMode.cs in Assets/Scripts/. These provide test setup; they are not a record of completed headset testing.']),
('Splash screen',[newpics[1]],['Existing splash/intro screenshot: Captures/Intro/intro-final.png.']),
('Sound effects',[],['CuttingManager.cs loads ScissorsSnip. PatternGlueZone.cs plays glue-point feedback. FinishingBoxingWorkflowManager.cs uses ShoeBrushBristles. SewingWorkflowManager.cs creates sewing-machine and accepted-stitch sounds. Scripts are in Assets/Scripts/.','A separate wiping-cloth sound was reported by the author but was not independently confirmed in the file review.'])]
for row,(label,images,texts) in zip(rows,entries):
 cells=row.findall(q('tc'))
 for cell in cells:
  for child in list(cell):
   if child.tag!=q('tcPr'):cell.remove(child)
 p=deepcopy(labelpat);fill(p,label);cells[0].append(p)
 for image in images:cells[1].append(deepcopy(image))
 for text in texts:
  p=deepcopy(proofpat);fill(p,text);cells[1].append(p)
 # Keep each proof row together to avoid captions separating from their evidence.
 trpr=row.find(q('trPr'))
 if trpr is None:trpr=E.SubElement(row,q('trPr'));row.insert(0,trpr)
 cant=trpr.find(q('cantSplit'))
 if cant is None:cant=E.SubElement(trpr,q('cantSplit'))
 cant.set(q('val'),'1')
# Begin proof section on a fresh page, preserving the sample heading.
for p in body.findall(q('p')):
 if ''.join(p.xpath('.//w:t/text()',namespaces=ns))=='Proof of Accomplishments:':
  pp=p.find(q('pPr'))
  if pp is None:pp=E.SubElement(p,q('pPr'));p.insert(0,pp)
  E.SubElement(pp,q('pageBreakBefore'))
# Remove any inherited trailing page break that created the sample's blank last page.
last=body.findall(q('p'))[-1]
if not ''.join(last.xpath('.//w:t/text()',namespaces=ns)):
 for b in last.xpath('.//w:br|./w:pPr/w:pageBreakBefore',namespaces=ns):b.getparent().remove(b)
parts['word/document.xml']=E.tostring(r,xml_declaration=True,encoding='UTF-8',standalone=True);parts['word/_rels/document.xml.rels']=E.tostring(rels,xml_declaration=True,encoding='UTF-8',standalone=True)
out=base/'Docs/Weekly Accomplishment Report - Gemil Bryle B. Bangate - Revised.docx'
with ZipFile(out,'w',ZIP_DEFLATED) as z:
 for n,v in parts.items():z.writestr(n,v)
(work/'revised-artifact.md').write_text('Reference: '+str(ref)+'\nSHA256: '+hashlib.sha256(ref.read_bytes()).hexdigest()+'\nPreserve supplied school metadata, title, Arial Narrow 12pt, bold topic headings, bullet paragraph patterns, page geometry and bordered proof table. Replace only accomplishment and proof content. Use reported accomplishments without inheriting unrelated sample claims or Codex delegation. Original sample has six rendered pages including a blank last page. Proof table reuses seven rows, with genuine existing images and source text.\n',encoding='utf-8')
print(out)
