using System;
using System.Collections.Generic;
using System.Linq;

namespace DesktopAlign {
    // Pure fixtures only: no Shell Capture/Apply, filesystem access, or personal path dependency.
    public static class LayoutLearningTests {
        private const string UserDesktop = @"C:\Fixture\Desktop\";
        private const string PublicDesktop = @"C:\Fixture\PublicDesktop\";

        public static string Run() {
            var passed = new List<string>();
            RunCase(passed, "current 25-item manual layout round-trips exactly", () => {
                var snapshot = Current();
                var learned = LayoutLearner.Learn(snapshot, new LayoutRules());
                var plan = LayoutPlanner.Build(snapshot, learned);
                AssertPlan(snapshot, plan);
                Require(snapshot.Items.Count == 25, "The real-layout fixture lost an item.");
                Require(learned.SavedSides != null && learned.SavedSides.Length == 17, "All 17 edge items must be saved.");
                Require(learned.Work.Length == 8 && plan.WorkCount == 8, "All eight work entries must be saved.");
                foreach (var item in snapshot.Items)
                    Require(Same(Position(plan,item.Id),item.Position), "Learning moved " + item.Name + " in the unchanged configuration.");
                AssertWorkOrder(snapshot, plan, OrderedTopIds(snapshot));
            });
            RunCase(passed, "narrow-screen work row reaching both inner edge columns remains work", () => {
                var snapshot=Narrow();
                var expected=snapshot.Items.Where(i=>i.Position.Y==1&&i.Position.X>22&&i.Position.X<22+9*76)
                    .OrderBy(i=>i.Position.X).Select(i=>i.Id).ToArray();
                Require(expected.Length==8,"The narrow fixture must fill columns 1 through columns-2.");
                var learned=LayoutLearner.Learn(snapshot,new LayoutRules());
                Require(learned.Work.SequenceEqual(expected),"The inner-edge work entries were mistaken for side anchors.");
                Require(!learned.SavedSides.Any(a=>expected.Contains(a.Id)),"A work entry was also saved in an edge group.");
                var plan=LayoutPlanner.Build(snapshot,learned);
                AssertPlan(snapshot,plan);AssertWorkOrder(snapshot,plan,expected);
                foreach(var item in snapshot.Items)
                    Require(Same(Position(plan,item.Id),item.Position),"The narrow layout moved while being learned.");
            });
            RunCase(passed, "known folder shortcuts at inner edges stay side but can move into central work", () => {
                var snapshot=Narrow();
                snapshot.Items.RemoveAll(i=>i.Name=="Schedule.pdf"||i.Name=="LabPaper");
                var download=Item(snapshot,"Downloads");
                SetGrid(snapshot,download,1,0);
                var rightFolder=Add(snapshot,"right folder",UserDesktop+"right folder.lnk",true,8,0);
                var previous=new LayoutRules();previous.Right=previous.Right.Concat(new[]{rightFolder.Name}).ToArray();
                var learned=LayoutLearner.Learn(snapshot,previous);
                Require(!learned.Work.Contains(download.Id)&&!learned.Work.Contains(rightFolder.Id),"Known boundary folders were reclassified as work.");
                var leftAnchor=learned.SavedSides.Single(a=>a.Id==download.Id);
                var rightAnchor=learned.SavedSides.Single(a=>a.Id==rightFolder.Id);
                Require(leftAnchor.Side=="left"&&leftAnchor.Column==1&&leftAnchor.Row==0&&!leftAnchor.FromBottom,
                    "The known left folder lost its inner-edge anchor.");
                Require(rightAnchor.Side=="right"&&rightAnchor.Column==1&&rightAnchor.Row==0&&!rightAnchor.FromBottom,
                    "The known right folder lost its inner-edge anchor.");
                var plan=LayoutPlanner.Build(snapshot,learned);
                AssertPlan(snapshot,plan);AssertWorkOrder(snapshot,plan,learned.Work);
                Require(Same(Position(plan,download.Id),download.Position)&&Same(Position(plan,rightFolder.Id),rightFolder.Position),
                    "Known boundary folders did not keep their manual positions.");
                // Relearn from exact saved identities, then intentionally move the left folder into the middle.
                var displaced=snapshot.Items.Single(i=>i.Position.X==22+4*76&&i.Position.Y==1);
                SetGrid(snapshot,displaced,1,0);SetGrid(snapshot,download,4,0);
                var moved=LayoutLearner.Learn(snapshot,learned);
                Require(moved.Work.Contains(download.Id)&&!moved.SavedSides.Any(a=>a.Id==download.Id),
                    "A known folder moved into the central work row could not become work.");
                Require(moved.SavedSides.Any(a=>a.Id==rightFolder.Id)&&!moved.Work.Contains(rightFolder.Id),
                    "A saved right-boundary identity did not stay in its side group.");
                // The outermost column remains a side group even for an explicitly known work entry.
                SetGrid(snapshot,Item(snapshot,"此电脑"),0,1);SetGrid(snapshot,download,0,0);
                var outer=LayoutLearner.Learn(snapshot,moved);
                Require(outer.SavedSides.Any(a=>a.Id==download.Id&&a.Side=="left"&&a.Column==0)&&!outer.Work.Contains(download.Id),
                    "An outermost-column folder was treated as a top work entry.");
            });
            RunCase(passed, "work order follows horizontal positions rather than item enumeration", () => {
                var snapshot = Current();
                Swap(snapshot,"Research","Assets");
                snapshot.Items.Reverse();
                var wanted = OrderedTopIds(snapshot);
                var learned = LayoutLearner.Learn(snapshot, new LayoutRules());
                Require(learned.Work.SequenceEqual(wanted), "Saved work order did not follow left-to-right positions.");
                AssertWorkOrder(snapshot, LayoutPlanner.Build(snapshot, learned), wanted);
            });
            RunCase(passed, "missing work compacts and new work appends without reordering saved work", () => {
                var snapshot = Current();
                Swap(snapshot,"Research","Assets");
                var learned = LayoutLearner.Learn(snapshot, new LayoutRules());
                string removed = Item(snapshot,"Courses").Id;
                snapshot.Items.RemoveAll(i=>i.Id==removed);
                var z = Add(snapshot,"project z",UserDesktop+"project z.lnk",true,4,4);
                var a = Add(snapshot,"project a",UserDesktop+"project a.lnk",true,4,5);
                string[] wanted = learned.Work.Where(id=>id!=removed).Concat(new[]{a.Id,z.Id}).ToArray();
                var plan = LayoutPlanner.Build(snapshot, learned);
                AssertPlan(snapshot, plan);
                AssertWorkOrder(snapshot,plan,wanted);
            });
            RunCase(passed, "left-right swaps and order changes become saved anchors", () => {
                var snapshot = Current();
                Swap(snapshot,"NetUtils","net");
                Swap(snapshot,"Dev","office");
                Swap(snapshot,"ShareInput","align");
                var learned = LayoutLearner.Learn(snapshot,new LayoutRules());
                var plan = LayoutPlanner.Build(snapshot,learned);
                foreach(string name in new[]{"NetUtils","net","Dev","office","ShareInput","align"}) {
                    var item=Item(snapshot,name);
                    Require(Same(Position(plan,item.Id),item.Position),"Saved manual order was replaced by the old group: "+name);
                }
                var net2=learned.SavedSides.Single(p=>p.Id==Item(snapshot,"NetUtils").Id);
                var net=learned.SavedSides.Single(p=>p.Id==Item(snapshot,"net").Id);
                Require(net2.Side=="right" && net.Side=="left","Side changes did not supersede previous category names.");
            });
            RunCase(passed, "right lower items retain bottom distance after screen and DPI changes", () => {
                var snapshot=Current();
                SetGrid(snapshot,Item(snapshot,"ShareInput"),20,7);
                var learned=LayoutLearner.Learn(snapshot,new LayoutRules());
                var cross=learned.SavedSides.Single(p=>p.Id==Item(snapshot,"ShareInput").Id);
                Require(cross.Side=="right" && cross.Column==1 && cross.FromBottom && cross.Row==2,"The second right column or bottom distance was not recorded.");
                var small=Clone(snapshot);
                ChangeGeometry(small,0,0,1920,1032,96,76,88,32,22,1);
                var plan=LayoutPlanner.Build(small,learned);
                AssertPlan(small,plan);
                foreach(var anchor in learned.SavedSides) {
                    var p=Position(plan,anchor.Id);
                    int expectedCol=anchor.Side=="left"?anchor.Column:plan.Columns-1-anchor.Column;
                    int expectedRow=anchor.FromBottom?plan.Rows-1-anchor.Row:anchor.Row;
                    Require(p.X==small.Primary.WorkArea.Left+small.GridOffset.X+expectedCol*small.Spacing.X &&
                        p.Y==small.Primary.WorkArea.Top+small.GridOffset.Y+expectedRow*small.Spacing.Y,
                        "An anchor lost its edge-relative cell after DPI/resolution change.");
                }
                AssertWorkOrder(small,plan,learned.Work);
            });
            RunCase(passed, "175 percent and translated primary work areas remain bounded", () => {
                var original=Current();
                var learned=LayoutLearner.Learn(original,new LayoutRules());
                var changed=Clone(original);
                ChangeGeometry(changed,-2560,80,2560,1356,168,133,145,56,38,2);
                changed.Displays.Add(new DisplayInfo {DeviceName="secondary",DeviceId="secondary",IsPrimary=false,
                    Bounds=new IntRect{Left=0,Top=0,Right=1920,Bottom=1080},WorkArea=new IntRect{Left=0,Top=0,Right=1920,Bottom=1032},DpiX=96,DpiY=96});
                var plan=LayoutPlanner.Build(changed,learned);
                AssertPlan(changed,plan);
                AssertWorkOrder(changed,plan,learned.Work);
                Require(Position(plan,Item(changed,"Microsoft Edge").Id).X==-2560+38+(plan.Columns-1)*133,"Right anchor did not follow the primary work area.");
                Require(Position(plan,Item(changed,"回收站").Id).Y==80+2+(plan.Rows-1)*145,"Bottom anchor did not follow the primary work area.");
            });
            RunCase(passed, "short-screen side overflow stays on primary without collisions", () => {
                var snapshot=Current();
                var learned=LayoutLearner.Learn(snapshot,new LayoutRules());
                ChangeGeometry(snapshot,0,0,1920,760,96,76,88,32,22,1);
                var plan=LayoutPlanner.Build(snapshot,learned);
                AssertPlan(snapshot,plan);
                AssertWorkOrder(snapshot,plan,learned.Work);
                Require(plan.Rows<9,"This fixture must exercise left-column overflow.");
            });
            RunCase(passed, "missing side identities are skipped and same-name items do not impersonate them", () => {
                var snapshot=Current();
                var learned=LayoutLearner.Learn(snapshot,new LayoutRules());
                var original=Item(snapshot,"ChatGPT");
                var expectedPoint=new IntPoint(original.Position.X,original.Position.Y);
                snapshot.Items.Remove(original);
                var duplicate=Add(snapshot,"ChatGPT",PublicDesktop+"ChatGPT.lnk",false,5,4);
                var plan=LayoutPlanner.Build(snapshot,learned);
                AssertPlan(snapshot,plan);
                Require(!plan.Placements.Any(p=>p.Id==original.Id),"A removed shortcut was recreated.");
                Require(!Same(Position(plan,duplicate.Id),expectedPoint),"A different shortcut with the same name stole the missing saved anchor.");
                Require(plan.TemporaryCount==1,"An unknown same-name shortcut should remain in the temporary group.");
            });
            RunCase(passed, "two work shortcuts with the same display name retain distinct identities", () => {
                var snapshot=Current();
                var work=snapshot.Items.Where(i=>IsMiddleTop(snapshot,i)).OrderBy(i=>i.Position.X).ToList();
                var second=Add(snapshot,"shared project",PublicDesktop+"shared.lnk",true,14,0);
                var first=Add(snapshot,"shared project",UserDesktop+"shared.lnk",true,15,0);
                work.Add(second);work.Add(first);
                for(int i=0;i<work.Count;i++) SetGrid(snapshot,work[i],6+i,0);
                var learned=LayoutLearner.Learn(snapshot,new LayoutRules());
                Require(learned.Work.SequenceEqual(work.Select(i=>i.Id)),"Same-name work entries lost their exact identities or order.");
                var plan=LayoutPlanner.Build(snapshot,learned);
                AssertPlan(snapshot,plan);
                AssertWorkOrder(snapshot,plan,learned.Work);
                Require(Position(plan,second.Id).X<Position(plan,first.Id).X,"Same-name identities were reordered by path.");
            });
            RunCase(passed, "middle temporary files and software are not learned as fixed groups", () => {
                var snapshot=Current();
                var note=Add(snapshot,"temporary note.txt",UserDesktop+"temporary note.txt",false,4,3);
                var app=Add(snapshot,"temporary app",UserDesktop+"temporary app.lnk",false,4,4);
                var learned=LayoutLearner.Learn(snapshot,new LayoutRules());
                Require(!learned.Work.Contains(note.Id)&&!learned.Work.Contains(app.Id),"Middle temporary entries became work shortcuts.");
                Require(!learned.SavedSides.Any(p=>p.Id==note.Id||p.Id==app.Id),"Middle temporary entries became edge anchors.");
                var plan=LayoutPlanner.Build(snapshot,learned);
                AssertPlan(snapshot,plan);
                Require(plan.TemporaryCount==2,"Temporary entries were not retained as temporary.");
            });
            RunCase(passed, "software on the middle top row is rejected", () => {
                var snapshot=Current();
                Add(snapshot,"unclassified app",UserDesktop+"unclassified app.lnk",false,5,0);
                Reject(()=>LayoutLearner.Learn(snapshot,new LayoutRules()),"A software launcher on the work row was accepted.");
            });
            RunCase(passed, "an explicit existing document on the work row is accepted", () => {
                var snapshot=Current();
                var pdf=Item(snapshot,"Schedule.pdf");
                Require(!pdf.IsWorkShortcut,"The PDF fixture must exercise explicit legacy Work matching.");
                var learned=LayoutLearner.Learn(snapshot,new LayoutRules());
                Require(learned.Work.Contains(pdf.Id),"The explicit PDF entry was lost while learning exact identities.");
            });
            RunCase(passed, "a desktop item on a secondary monitor is rejected", () => {
                var snapshot=Current();
                snapshot.Displays.Add(new DisplayInfo {DeviceName="secondary",DeviceId="secondary",IsPrimary=false,
                    Bounds=new IntRect{Left=2560,Top=0,Right=4480,Bottom=1080},WorkArea=new IntRect{Left=2560,Top=0,Right=4480,Bottom=1032},DpiX=96,DpiY=96});
                var item=Item(snapshot,"ChatGPT");
                item.Position=new IntPoint(2600,200);item.ViewPosition=new IntPoint(2600,200);
                Reject(()=>LayoutLearner.Learn(snapshot,new LayoutRules()),"A secondary-monitor position was saved.");
            });
            RunCase(passed, "off-grid positions are rejected instead of silently approximated", () => {
                var snapshot=Current();
                Item(snapshot,"ChatGPT").Position.X+=12;
                Reject(()=>LayoutLearner.Learn(snapshot,new LayoutRules()),"A position over the 2px grid tolerance was accepted.");
            });
            RunCase(passed, "duplicate occupied cells and duplicate identities are rejected", () => {
                var snapshot=Current();
                Item(snapshot,"Kiro").Position=new IntPoint(Item(snapshot,"ChatGPT").Position.X,Item(snapshot,"ChatGPT").Position.Y);
                Reject(()=>LayoutLearner.Learn(snapshot,new LayoutRules()),"Overlapping manual icons were accepted.");
                snapshot=Current();
                Item(snapshot,"Kiro").Id=Item(snapshot,"ChatGPT").Id;
                Reject(()=>LayoutLearner.Learn(snapshot,new LayoutRules()),"Duplicate stable identities were accepted.");
            });
            RunCase(passed, "learning does not mutate previous rules or captured positions", () => {
                var snapshot=Current();
                var previous=new LayoutRules();
                string beforeRules=RulesFingerprint(previous);
                string beforeItems=ItemsFingerprint(snapshot);
                var learned=LayoutLearner.Learn(snapshot,previous);
                Require(!Object.ReferenceEquals(previous,learned),"Learning returned and mutated the original rules object.");
                Require(beforeRules==RulesFingerprint(previous)&&previous.SavedSides==null,"Legacy rules were changed before saving.");
                Require(beforeItems==ItemsFingerprint(snapshot),"Learning modified its input snapshot.");
                string learnedBefore=RulesFingerprint(learned);
                LayoutLearner.Learn(snapshot,learned);
                Require(learnedBefore==RulesFingerprint(learned),"Relearning mutated the previous saved layout.");
            });
            return passed.Count+" layout-learning tests passed: "+String.Join("; ",passed);
        }

        private static DesktopSnapshot Current() {
            var s=new DesktopSnapshot{Items=new List<DesktopItem>(),Displays=new List<DisplayInfo>(),ViewOrigin=new IntPoint(0,0)};
            ChangeGeometry(s,0,0,2560,1368,144,115,132,48,33,2);
            string[] left={"此电脑","Downloads","NetUtils","Dev","office","model","social","tools","media"};
            for(int row=0;row<left.Length;row++) {
                string name=left[row];
                string id=row==0?"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}":UserDesktop+name+(row==1?".lnk":"");
                Add(s,name,id,row==1,0,row);
            }
            string[] work={"Schedule.pdf","Research","Projects","Courses","TeamNotes","Videos","Assets","LabPaper"};
            for(int i=0;i<work.Length;i++) Add(s,work[i],UserDesktop+work[i]+(i==0?"":".lnk"),i!=0,7+i,0);
            Add(s,"ChatGPT",UserDesktop+"ChatGPT.lnk",false,1,3);
            Add(s,"Kiro",UserDesktop+"Kiro.lnk",false,1,4);
            Add(s,"FocusTimer",PublicDesktop+"FocusTimer.lnk",false,1,5);
            Add(s,"Microsoft Edge",UserDesktop+"Microsoft Edge.lnk",false,21,0);
            Add(s,"net",UserDesktop+"net",false,21,1);
            Add(s,"ShareInput",UserDesktop+"ShareInput.lnk",false,21,7);
            Add(s,"align",UserDesktop+"align.lnk",false,21,8);
            Add(s,"回收站","::{645FF040-5081-101B-9F08-00AA002F954E}",false,21,9);
            return s;
        }
        private static DesktopSnapshot Narrow() {
            var snapshot=Current();
            var cells=snapshot.Items.Select(i=>new{Item=i,Column=(i.Position.X-33)/115,Row=(i.Position.Y-2)/132}).ToArray();
            ChangeGeometry(snapshot,0,0,760,968,96,76,88,32,22,1);
            foreach(var cell in cells) {
                int column=cell.Column;
                if(cell.Row==0&&column>=7&&column<=14) column-=6;
                else if(column>=20) column-=12;
                SetGrid(snapshot,cell.Item,column,cell.Row);
            }
            return snapshot;
        }
        private static void ChangeGeometry(DesktopSnapshot s,int x,int y,int width,int height,uint dpi,int sx,int sy,int icon,int ox,int oy) {
            s.Primary=new DisplayInfo{DeviceName="primary",DeviceId="fixture-primary",IsPrimary=true,DpiX=dpi,DpiY=dpi,
                Bounds=new IntRect{Left=x,Top=y,Right=x+width,Bottom=y+height+48},WorkArea=new IntRect{Left=x,Top=y,Right=x+width,Bottom=y+height}};
            s.Displays=new List<DisplayInfo>{s.Primary};s.Spacing=new IntPoint(sx,sy);s.RawSpacing=new IntPoint(sx,sy);
            s.GridOffset=new IntPoint(ox,oy);s.IconSize=icon;s.LogicalIconSize=32;s.ViewDpi=dpi;s.ViewOrigin=new IntPoint(x,y);
        }
        private static DesktopItem Add(DesktopSnapshot s,string name,string id,bool isWork,int col,int row) {
            var item=new DesktopItem{Id=id,Name=name,ParsingName=id,IsWorkShortcut=isWork};
            SetGrid(s,item,col,row);s.Items.Add(item);return item;
        }
        private static void SetGrid(DesktopSnapshot s,DesktopItem item,int col,int row) {
            item.Position=new IntPoint(s.Primary.WorkArea.Left+s.GridOffset.X+col*s.Spacing.X,s.Primary.WorkArea.Top+s.GridOffset.Y+row*s.Spacing.Y);
            item.ViewPosition=new IntPoint(item.Position.X-s.ViewOrigin.X,item.Position.Y-s.ViewOrigin.Y);
        }
        private static DesktopItem Item(DesktopSnapshot s,string name) {return s.Items.Single(i=>i.Name==name);}
        private static void Swap(DesktopSnapshot s,string first,string second) {
            var a=Item(s,first);var b=Item(s,second);var p=a.Position;var v=a.ViewPosition;
            a.Position=b.Position;a.ViewPosition=b.ViewPosition;b.Position=p;b.ViewPosition=v;
        }
        private static DesktopSnapshot Clone(DesktopSnapshot s) {
            var clone=new DesktopSnapshot{Items=s.Items.Select(i=>new DesktopItem{Id=i.Id,Name=i.Name,ParsingName=i.ParsingName,
                IsWorkShortcut=i.IsWorkShortcut,Position=new IntPoint(i.Position.X,i.Position.Y),ViewPosition=new IntPoint(i.ViewPosition.X,i.ViewPosition.Y)}).ToList()};
            ChangeGeometry(clone,s.Primary.WorkArea.Left,s.Primary.WorkArea.Top,s.Primary.WorkArea.Width,s.Primary.WorkArea.Height,s.Primary.DpiX,s.Spacing.X,s.Spacing.Y,s.IconSize,s.GridOffset.X,s.GridOffset.Y);
            return clone;
        }
        private static bool IsMiddleTop(DesktopSnapshot s,DesktopItem i) {
            int col=(i.Position.X-s.Primary.WorkArea.Left-s.GridOffset.X)/s.Spacing.X;
            int columns=Math.Min(s.Primary.WorkArea.Width/s.Spacing.X,(s.Primary.WorkArea.Width-s.GridOffset.X-s.IconSize)/s.Spacing.X+1);
            return i.Position.Y==s.Primary.WorkArea.Top+s.GridOffset.Y&&col>=2&&col<columns-2;
        }
        private static string[] OrderedTopIds(DesktopSnapshot s) {return s.Items.Where(i=>IsMiddleTop(s,i)).OrderBy(i=>i.Position.X).Select(i=>i.Id).ToArray();}
        private static DesktopPlacement Position(LayoutPlan p,string id) {return p.Placements.Single(x=>x.Id==id);}
        private static bool Same(DesktopPlacement p,IntPoint point) {return p.X==point.X&&p.Y==point.Y;}
        private static void AssertPlan(DesktopSnapshot s,LayoutPlan p) {
            Require(p.Placements.Count==s.Items.Count,"Plan did not include exactly all current items.");
            Require(p.Placements.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()==s.Items.Count,"Plan contains duplicate identities.");
            LayoutPlanner.Validate(s,p.Placements);
            foreach(var position in p.Placements) {
                Require(s.Primary.WorkArea.Contains(position.X,position.Y)&&s.Primary.WorkArea.Contains(position.X+s.IconSize-1,position.Y+s.IconSize-1),"An icon escaped the primary work area.");
                Require((position.X-s.Primary.WorkArea.Left-s.GridOffset.X)%s.Spacing.X==0&&
                    (position.Y-s.Primary.WorkArea.Top-s.GridOffset.Y)%s.Spacing.Y==0,"An icon escaped the current physical grid.");
            }
        }
        private static void AssertWorkOrder(DesktopSnapshot s,LayoutPlan plan,IEnumerable<string> wanted) {
            var ids=wanted.ToArray();Require(plan.WorkCount==ids.Length,"Work count changed unexpectedly.");
            var points=ids.Select(id=>Position(plan,id)).ToArray();
            Require(points.All(p=>p.Y==s.Primary.WorkArea.Top+s.GridOffset.Y),"Work entries wrapped below the top row.");
            for(int i=1;i<points.Length;i++) Require(points[i].X-points[i-1].X==s.Spacing.X,"Work entries lost their compact saved order.");
            if(points.Length>0) {
                double center=(points.First().X+points.Last().X+s.IconSize)/2.0;
                double wantedCenter=s.Primary.WorkArea.Left+s.Primary.WorkArea.Width/2.0;
                Require(Math.Abs(center-wantedCenter)<=s.Spacing.X/2.0+0.001,"The learned work row is no longer centered.");
            }
        }
        private static string RulesFingerprint(LayoutRules r) {
            string sides=r.SavedSides==null?"<legacy>":String.Join(";",r.SavedSides.Select(s=>s.Id+"|"+s.Name+"|"+s.Side+"|"+s.Column+"|"+s.Row+"|"+s.FromBottom));
            return String.Join("\n",new[]{String.Join("|",r.Left),String.Join("|",r.Right),String.Join("|",r.Quick),String.Join("|",r.Work),String.Join("|",r.BottomRight),sides});
        }
        private static string ItemsFingerprint(DesktopSnapshot s) {return String.Join(";",s.Items.Select(i=>i.Id+"|"+i.Position.X+"|"+i.Position.Y+"|"+i.ViewPosition.X+"|"+i.ViewPosition.Y));}
        private static void Reject(Action action,string message) {
            bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Require(rejected,message);
        }
        private static void Require(bool condition,string message) {if(!condition)throw new InvalidOperationException(message);}
        private static void RunCase(List<string> passed,string name,Action test) {
            try{test();passed.Add(name);}catch(Exception ex){throw new InvalidOperationException("Layout-learning test failed: "+name+". "+ex.Message,ex);}
        }
    }
}
