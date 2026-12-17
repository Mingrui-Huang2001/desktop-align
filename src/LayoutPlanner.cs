using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DesktopAlign {
    public sealed class SavedSidePlacement {
        public string Id, Name, Side;
        public int Column, Row;
        public bool FromBottom;
    }
    public sealed class LayoutRules {
        public string[] Left = { "@computer", "Downloads", "NetUtils", "Dev", "office", "model", "social", "tools", "media" };
        public string[] Right = { "Microsoft Edge", "net" };
        public string[] Quick = { "ChatGPT", "FocusTimer" };
        public string[] Work = { "Schedule.pdf", "Research", "Projects", "Courses", "Music", "LabReport" };
        public string[] BottomRight = { "align" };
        // Null retains the original named groups. An empty array is a learned layout with no side entries.
        public SavedSidePlacement[] SavedSides = null;
    }
    public sealed class LayoutPlan {
        public List<DesktopPlacement> Placements = new List<DesktopPlacement>();
        public int Columns, Rows, TemporaryCount, WorkCount;
    }
    public static class LayoutPlanner {
        internal static bool Matches(DesktopItem item, string name) {
            string parsing = item.ParsingName ?? "";
            if(String.Equals(item.Id,name,StringComparison.OrdinalIgnoreCase) || String.Equals(parsing,name,StringComparison.OrdinalIgnoreCase)) return true;
            if (name == "@computer") return parsing.IndexOf("20D04FE0-3AEA-1069-A2D8-08002B30309D", StringComparison.OrdinalIgnoreCase) >= 0;
            if (name == "@recycle") return parsing.IndexOf("645FF040-5081-101B-9F08-00AA002F954E", StringComparison.OrdinalIgnoreCase) >= 0;
            string file = Path.GetFileName(parsing.TrimEnd('\\'));
            if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) file = Path.GetFileNameWithoutExtension(file);
            return String.Equals(file, name, StringComparison.OrdinalIgnoreCase) || String.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase);
        }
        internal static LayoutPlan Measure(DesktopSnapshot snapshot,out int left,out int top) {
            if (snapshot==null || snapshot.Primary==null || snapshot.Primary.WorkArea==null || snapshot.Spacing==null || snapshot.Items==null) throw new InvalidOperationException("无法识别主屏幕，未调整桌面。");
            var area = snapshot.Primary.WorkArea;
            int sx = snapshot.Spacing.X, sy = snapshot.Spacing.Y, icon = snapshot.IconSize;
            if (sx <= 0 || sy <= 0 || icon <= 0 || sx < icon || sy < icon) throw new InvalidOperationException("桌面图标尺寸异常，未调整桌面。");
            top = snapshot.GridOffset == null ? Math.Max(1,(int)snapshot.Primary.DpiY/96) : snapshot.GridOffset.Y;
            left = snapshot.GridOffset == null ? (sx-icon)/2 : snapshot.GridOffset.X;
            if(top<0||left<0||top>=sy||left>=sx) throw new InvalidOperationException("桌面网格偏移异常，未调整桌面。");
            var plan = new LayoutPlan { Columns = Math.Min(area.Width / sx, (area.Width-left-icon)/sx+1), Rows = (area.Height - top) / sy };
            if (plan.Columns < 5 || plan.Rows < 4) throw new InvalidOperationException("主屏可用空间过小。请减小桌面图标或提高分辨率后重试。");
            if (snapshot.Items.Count > plan.Columns * plan.Rows) throw new InvalidOperationException("主屏容纳不下全部图标，本次未调整，也不会移到副屏。");
            if(snapshot.Items.Any(i=>i==null || String.IsNullOrWhiteSpace(i.Id))) throw new InvalidOperationException("发现无法识别的桌面项目，未调整桌面。");
            if (snapshot.Items.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count() != snapshot.Items.Count) throw new InvalidOperationException("发现重复的桌面项目标识，未调整桌面。");
            return plan;
        }
        public static LayoutPlan Build(DesktopSnapshot snapshot, LayoutRules rules) {
            if(rules==null) throw new InvalidOperationException("桌面规则无效，未调整桌面。");
            int left,top;
            var plan=Measure(snapshot,out left,out top);
            var area=snapshot.Primary.WorkArea;
            int sx=snapshot.Spacing.X,sy=snapshot.Spacing.Y,icon=snapshot.IconSize;
            bool[,] used = new bool[plan.Columns, plan.Rows];
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            Action<DesktopItem, int, int> put = (item, col, row) => {
                if (col < 0 || col >= plan.Columns || row < 0 || row >= plan.Rows || used[col,row]) throw new InvalidOperationException("布局区域冲突，未调整桌面。");
                used[col,row] = true;
                assigned.Add(item.Id);
                plan.Placements.Add(new DesktopPlacement { Id = item.Id, X = area.Left + left + col * sx, Y = area.Top + top + row * sy });
            };
            Func<string, DesktopItem> find = name => snapshot.Items.Where(i => !assigned.Contains(i.Id) && Matches(i, name)).OrderBy(i => i.ParsingName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            int leftCols;
            if(rules.SavedSides!=null) {
                leftCols=PlaceSavedSides(snapshot,rules.SavedSides,plan,used,put);
            } else {
                leftCols = (rules.Left.Length + plan.Rows - 1) / plan.Rows;
                for (int i=0; i<rules.Left.Length; i++) {
                    var item=find(rules.Left[i]); if(item!=null) put(item,i/plan.Rows,i%plan.Rows);
                }
                for (int i=0; i<rules.Right.Length && i<plan.Rows-1; i++) {
                    var item=find(rules.Right[i]); if(item!=null) put(item,plan.Columns-1,i);
                }
                var recycle=find("@recycle"); if(recycle!=null) put(recycle,plan.Columns-1,plan.Rows-1);
                int quickRow=Math.Min(4,plan.Rows-rules.Quick.Length);
                quickRow=Math.Max(0,quickRow);
                for(int i=0;i<rules.Quick.Length;i++) {
                    var item=find(rules.Quick[i]); if(item!=null) {
                        int slot=quickRow+i;
                        int col=leftCols+slot/plan.Rows, row=slot%plan.Rows;
                        if(col>=plan.Columns-1 || used[col,row]) throw new InvalidOperationException("快捷区空间不足，未调整桌面。");
                        put(item,col,row);
                    }
                }
                foreach(string name in rules.BottomRight) {
                    var item=find(name);
                    if(item==null) continue;
                    bool placed=false;
                    // Keep the lower-right launcher above the recycle bin. On short screens,
                    // use the nearest free column without displacing any existing group.
                    for(int c=plan.Columns-1;c>=0&&!placed;c--) {
                        for(int r=plan.Rows-2;r>=0;r--) {
                            if(used[c,r]) continue;
                            put(item,c,r); placed=true; break;
                        }
                    }
                }
            }
            // Fixed groups take precedence over both explicit and detected work entries.
            // Collect before placing so missing entries leave no gaps in the centered row.
            var fixedNames=(rules.SavedSides==null
                ? rules.Left.Concat(rules.Right).Concat(rules.Quick).Concat(rules.BottomRight)
                : rules.SavedSides.Select(s=>s.Id)).Concat(new[]{"@computer","@recycle"}).ToArray();
            Func<DesktopItem,bool> eligibleWork=item => !assigned.Contains(item.Id)
                && !fixedNames.Any(name=>Matches(item,name))
                && !(item.ParsingName??"").StartsWith("::",StringComparison.Ordinal)
                && !(item.ParsingName??"").StartsWith("shell:",StringComparison.OrdinalIgnoreCase);
            var workItems=new List<DesktopItem>();
            var workIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(string name in rules.Work) {
                var item=snapshot.Items.Where(i=>eligibleWork(i)&&!workIds.Contains(i.Id)&&Matches(i,name))
                    .OrderBy(i=>i.ParsingName,StringComparer.OrdinalIgnoreCase).ThenBy(i=>i.Id,StringComparer.Ordinal).FirstOrDefault();
                if(item!=null) { workItems.Add(item); workIds.Add(item.Id); }
            }
            foreach(var item in snapshot.Items.Where(i=>eligibleWork(i)&&i.IsWorkShortcut&&!workIds.Contains(i.Id))
                .OrderBy(i=>i.Name,StringComparer.OrdinalIgnoreCase).ThenBy(i=>i.Id,StringComparer.Ordinal)) {
                workItems.Add(item); workIds.Add(item.Id);
            }
            plan.WorkCount=workItems.Count;
            if(workItems.Count>0) {
                int workStart=-1;
                double bestError=Double.MaxValue;
                for(int start=0;start+workItems.Count<=plan.Columns;start++) {
                    double center=left+start*(double)sx+((workItems.Count-1)*(double)sx+icon)/2;
                    double error=Math.Abs(center-area.Width/2.0);
                    if(error>sx/2.0+0.001 || error>=bestError) continue;
                    bool available=true;
                    for(int i=0;i<workItems.Count;i++) if(used[start+i,0]) { available=false; break; }
                    if(available) { workStart=start; bestError=error; }
                }
                if(workStart<0) throw new InvalidOperationException("顶部工作入口无法在主屏居中排成一行。请减少工作入口、减小桌面图标或提高分辨率；本次未调整。");
                for(int i=0;i<workItems.Count;i++) put(workItems[i],workStart+i,0);
            }
            var pending=snapshot.Items.Where(i=>!assigned.Contains(i.Id)).OrderBy(i=>i.Name,StringComparer.OrdinalIgnoreCase).ThenBy(i=>i.Id,StringComparer.Ordinal).ToList();
            plan.TemporaryCount=pending.Count;
            var slots=new List<int[]>();
            // Temporary items grow downwards in the middle, leaving the fixed edge groups alone.
            for(int c=leftCols+1;c<plan.Columns-1;c++) for(int r=2;r<plan.Rows;r++) if(!used[c,r]) slots.Add(new[]{c,r});
            for(int c=leftCols+1;c<plan.Columns-1;c++) for(int r=0;r<Math.Min(2,plan.Rows);r++) if(!used[c,r]) slots.Add(new[]{c,r});
            // Only when the middle is full, consume other free cells on this same primary display.
            var listed=new HashSet<int>(slots.Select(s=>s[0]*plan.Rows+s[1]));
            for(int c=0;c<plan.Columns;c++) for(int r=0;r<plan.Rows;r++) if(!used[c,r]&&!listed.Contains(c*plan.Rows+r)) slots.Add(new[]{c,r});
            if(slots.Count<pending.Count) throw new InvalidOperationException("主屏可用空位不足，未调整桌面。");
            for(int i=0;i<pending.Count;i++) put(pending[i],slots[i][0],slots[i][1]);
            if(plan.Placements.Count!=snapshot.Items.Count) throw new InvalidOperationException("布局没有包含全部桌面项目，未调整桌面。");
            Validate(snapshot,plan.Placements);
            return plan;
        }
        private static int PlaceSavedSides(DesktopSnapshot snapshot,SavedSidePlacement[] saved,LayoutPlan plan,bool[,] used,Action<DesktopItem,int,int> put) {
            if(saved.Any(s=>s==null || String.IsNullOrWhiteSpace(s.Id) || (s.Side!="left" && s.Side!="right") || s.Column<0 || s.Column>1 || s.Row<0)
                || saved.Select(s=>s.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=saved.Length)
                throw new InvalidOperationException("保存的左右布局规则无效，未调整桌面。");
            var items=snapshot.Items.ToDictionary(i=>i.Id,StringComparer.OrdinalIgnoreCase);
            var overflow=new List<SavedSidePlacement>();
            int leftCols=1;
            // Reserve every anchor that still fits before relocating any short-screen overflow.
            foreach(var anchor in saved) {
                DesktopItem item;
                if(!items.TryGetValue(anchor.Id,out item)) continue;
                int col=anchor.Side=="left"?anchor.Column:plan.Columns-1-anchor.Column;
                int row=anchor.FromBottom?plan.Rows-1-anchor.Row:anchor.Row;
                if(row>=0 && row<plan.Rows && !used[col,row]) {
                    put(item,col,row);
                    if(anchor.Side=="left") leftCols=Math.Max(leftCols,col+1);
                } else overflow.Add(anchor);
            }
            foreach(var anchor in overflow) {
                int preferredRow=Math.Max(0,Math.Min(plan.Rows-1,anchor.FromBottom?plan.Rows-1-anchor.Row:anchor.Row));
                var rows=Enumerable.Range(0,plan.Rows).OrderBy(row=>Math.Abs(row-preferredRow)).ThenBy(row=>row).ToArray();
                bool placed=false;
                for(int distance=anchor.Column;distance<plan.Columns && !placed;distance++) {
                    int col=anchor.Side=="left"?distance:plan.Columns-1-distance;
                    foreach(int row in rows) {
                        if(used[col,row]) continue;
                        put(items[anchor.Id],col,row);
                        if(anchor.Side=="left") leftCols=Math.Max(leftCols,col+1);
                        placed=true; break;
                    }
                }
                if(!placed) throw new InvalidOperationException("主屏放不下保存的左右图标，本次未调整，也不会移到副屏。");
            }
            // The existing temporary-zone rule leaves one further column after the left group.
            return Math.Min(plan.Columns-1,Math.Max(1,leftCols-1));
        }
        public static void Validate(DesktopSnapshot snapshot, IList<DesktopPlacement> positions) {
            var a=snapshot.Primary.WorkArea;
            int icon=snapshot.IconSize;
            var ids=new HashSet<string>(snapshot.Items.Select(i=>i.Id),StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var points=new HashSet<string>();
            foreach(var p in positions) {
                if(!ids.Contains(p.Id)||!seen.Add(p.Id)) throw new InvalidOperationException("桌面项目已变化，请重试。");
                if(p.X<a.Left||p.Y<a.Top||p.X+icon>a.Right||p.Y+icon>a.Bottom) throw new InvalidOperationException("目标位置超出当前主屏，未调整。");
                if(!points.Add(p.X+","+p.Y)) throw new InvalidOperationException("目标位置重复，未调整。");
            }
            for(int i=0;i<positions.Count;i++) for(int j=i+1;j<positions.Count;j++)
                if(Math.Abs((long)positions[i].X-positions[j].X)<icon && Math.Abs((long)positions[i].Y-positions[j].Y)<icon)
                    throw new InvalidOperationException("目标图标相互重叠，未调整。");
        }
    }
}
