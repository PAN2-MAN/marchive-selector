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
MoveRules.Restore(second,collision,src);
Assert(File.Exists(collision)&&!File.Exists(second)&&File.ReadAllText(collision)=="dummy","restore original name");
failed=false;try{MoveRules.Restore(first,collision,src);}catch(IOException){failed=true;}
Assert(failed&&File.Exists(first)&&File.ReadAllText(collision)=="dummy","restore collision preserves both");
var recycleCandidate=Make("recycle-test.jpg");
RecycleRules.Validate(recycleCandidate,src);
Assert(File.ReadAllText(recycleCandidate)=="dummy","recycle preflight leaves candidate intact");
failed=false;try{RecycleRules.Validate(existing,src);}catch(IOException){failed=true;}
Assert(failed&&File.ReadAllText(existing)=="existing","recycle rejects outside root");
failed=false;try{RecycleRules.Validate(Path.Combine(src,"missing.jpg"),src);}catch(IOException){failed=true;}
Assert(failed,"recycle rejects missing file");
var sibling=Path.Combine(root,"source-other");Directory.CreateDirectory(sibling);
var siblingFile=Path.Combine(sibling,"dummy.jpg");File.WriteAllText(siblingFile,"dummy");
failed=false;try{RecycleRules.Validate(siblingFile,src);}catch(IOException){failed=true;}
Assert(failed&&File.Exists(siblingFile),"recycle rejects sibling prefix");
}finally{Directory.Delete(root,true);}
