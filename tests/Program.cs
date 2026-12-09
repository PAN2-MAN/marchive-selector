var root=Path.Combine(Path.GetTempPath(),"marchive-test-"+Guid.NewGuid().ToString("N"));
var src=Path.Combine(root,"source");var dst=Path.Combine(root,"destination");Directory.CreateDirectory(src);Directory.CreateDirectory(dst);
void Assert(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);Console.WriteLine("PASS: "+label);}
string Make(string name){var p=Path.Combine(src,name);File.WriteAllText(p,"dummy");File.SetCreationTime(p,new DateTime(2025,3,4,12,0,0));return p;}
try{
foreach(var item in new[]{("20261208_a.jpg","2026/12/08"),("1500x500_a.jpg","header"),("a400x400.jpg","icon"),("20261208_400x400.jpg","2026/12/08"),("20260230_a.jpg","2025/03/04"),("other.jpg","2025/03/04")}){
var p=Make(item.Item1);var expected=Path.Combine(dst,item.Item2.Replace('/',Path.DirectorySeparatorChar),item.Item1);var actual=MoveRules.MoveOne(p,dst,src);Assert(Path.GetFullPath(actual)==expected&&!File.Exists(p)&&File.ReadAllText(expected)=="dummy",item.Item1);}
var collision=Make("20261208_a.jpg");var existing=Path.Combine(dst,"2026","12","08","20261208_a.jpg");File.WriteAllText(existing,"existing");
bool failed=false;try{MoveRules.MoveOne(collision,dst,src);}catch(IOException){failed=true;}Assert(failed&&File.ReadAllText(collision)=="dummy"&&File.ReadAllText(existing)=="existing","collision preserves both");
failed=false;try{MoveRules.MoveOne(collision,Path.Combine(root,"missing"),src);}catch(IOException){failed=true;}Assert(failed&&File.Exists(collision),"missing destination preserves source");
failed=false;try{MoveRules.MoveOne(collision,src,src);}catch(IOException){failed=true;}Assert(failed&&File.Exists(collision),"overlap rejected");
var first=MoveRules.MoveOne(collision,dst,src,true);
Assert(Path.GetFileName(first)=="20261208_a-01.jpg"&&File.ReadAllText(existing)=="existing"&&File.ReadAllText(first)=="dummy","keep both suffix 01");
var second=MoveRules.MoveOne(Make("20261208_a.jpg"),dst,src,true);
Assert(Path.GetFileName(second)=="20261208_a-02.jpg"&&File.ReadAllText(first)=="dummy","skip occupied suffix");
}finally{Directory.Delete(root,true);}

Assert(ScrollAnchor.Find(7,4,i=>i==2||i==4)==3,"scroll previous surviving");
Assert(ScrollAnchor.Find(4,1,i=>i<=1)==2,"scroll next fallback");
Assert(ScrollAnchor.Find(2,1,i=>true)==-1,"scroll empty");
Assert(ScrollAnchor.Find(5,3,i=>i==3)==2,"scroll failed item remains eligible");
Assert(ScrollAnchor.Find(5,3,i=>i>=1&&i<=3)==0,"scroll skips unavailable");

var gesture=new PreviewGesture();
gesture.Begin(10,10);Assert(gesture.IsClick(12,13),"video click small movement");
gesture.Begin(10,10);Assert(gesture.Move(16,10)&&!gesture.IsClick(10,10),"video drag remains drag after returning");
gesture.Begin(10,10);Assert(!gesture.IsClick(10,16),"video release displacement");
gesture.Begin(10,10);Assert(gesture.IsClick(10,10),"video gesture resets");

var restored=ReloadSelection.Restore(new[]{"new.jpg","B.jpg"},new HashSet<string>(new[]{"a.jpg","b.jpg"},StringComparer.OrdinalIgnoreCase),"b.jpg","a.jpg");
Assert(restored.Selected.SequenceEqual(new[]{1})&&restored.Anchor==1&&restored.Preview==null,"reload preserves surviving selection and drops missing preview");
restored=ReloadSelection.Restore(new[]{"a.jpg"},new HashSet<string>(),"missing.jpg","A.jpg");
Assert(restored.Selected.Count==0&&restored.Anchor==-1&&restored.Preview=="a.jpg","reload restores preview independently");

Assert(ReloadSelection.SameThumbnail(100,200,100,200),"thumbnail unchanged");
Assert(!ReloadSelection.SameThumbnail(100,200,101,200),"thumbnail length changed");
Assert(!ReloadSelection.SameThumbnail(100,200,100,201),"thumbnail timestamp changed");

var undoRoot=Path.Combine(Path.GetTempPath(),"undo-test-"+Guid.NewGuid().ToString("N"));
try{var s=Path.Combine(undoRoot,"source");var d=Path.Combine(undoRoot,"destination");Directory.CreateDirectory(s);Directory.CreateDirectory(d);var original=Path.Combine(s,"2026","12","08","a.jpg");var moved=Path.Combine(d,"a.jpg");File.WriteAllText(moved,"dummy");MoveRules.UndoOne(original,moved,s,d);Assert(File.ReadAllText(original)=="dummy"&&!File.Exists(moved),"undo recreates missing day");File.WriteAllText(moved,"other");bool blocked=false;try{MoveRules.UndoOne(original,moved,s,d);}catch(IOException){blocked=true;}Assert(blocked&&File.ReadAllText(original)=="dummy"&&File.ReadAllText(moved)=="other","undo collision preserves both");blocked=false;try{MoveRules.UndoOne(Path.Combine(undoRoot,"outside.jpg"),moved,s,d);}catch(IOException){blocked=true;}Assert(blocked&&File.Exists(moved),"undo rejects outside source");}finally{Directory.Delete(undoRoot,true);}
