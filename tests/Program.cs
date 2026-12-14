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
Assert(MoveRules.ScrollAnchorIndex(5,8,new HashSet<int>(),new HashSet<int>())==4,"scroll anchor uses immediate previous item");
Assert(MoveRules.ScrollAnchorIndex(5,8,new HashSet<int>{4},new HashSet<int>{3})==2,"scroll anchor skips removed and pending items");
Assert(MoveRules.ScrollAnchorIndex(0,4,new HashSet<int>(),new HashSet<int>())==1,"scroll anchor falls forward when no previous item");
Assert(MoveRules.ScrollAnchorIndex(1,3,new HashSet<int>{0,2},new HashSet<int>())==-1,"scroll anchor stays unchanged when no item remains");
Assert(ProgressRules.Status(true,false,false,false)==DayProgress.Unchecked,"existing unvisited day uses gray square");
Assert(ProgressRules.Status(true,false,false,true)==DayProgress.Partial,"viewed day uses yellow triangle");
Assert(ProgressRules.Status(true,false,true,true)==DayProgress.Completed,"completed day uses green circle");
Assert(ProgressRules.Status(false,false,false,false)==DayProgress.Missing,"missing day uses dark square");
Assert(ProgressRules.Status(true,true,false,false)==DayProgress.Current,"current day uses blue square");
Assert(ProgressRules.Status(false,false,true,true)==DayProgress.Completed,"completed deleted folder remains green");
Assert(ProgressRules.NextIndex(1,4,false)==2,"completion advances to next day");
Assert(ProgressRules.NextIndex(1,4,true)==1,"deleted empty day advances to shifted next day");
Assert(ProgressRules.NextIndex(3,4,false)==-1,"last day has no next day");
}finally{Directory.Delete(root,true);}
