using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DesktopAlign {
    public sealed class LayoutBackup {
        public string Created, Signature;
        public DesktopSnapshot Snapshot;
    }
    public static class LayoutService {
        public static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string Data = Path.Combine(Root, "data");
        public static JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        public static void Save(string path, object value) {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,Json.Serialize(value),new UTF8Encoding(false));
            if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
        }
        public static LayoutRules Rules() {
            string path=Path.Combine(Root,"rules.json");
            if(!File.Exists(path)) return new LayoutRules();
            var rules=Json.Deserialize<LayoutRules>(File.ReadAllText(path));
            if(rules==null||rules.Left==null||rules.Right==null||rules.Quick==null||rules.Work==null||rules.BottomRight==null) throw new InvalidOperationException("规则文件不完整，请恢复默认规则。");
            return rules;
        }
        public static string Signature(DesktopSnapshot s) {
            return Json.Serialize(new { Displays=s.Displays.OrderBy(d=>d.DeviceName).Select(d=>new {d.DeviceName,d.DeviceId,d.IsPrimary,d.Bounds,d.WorkArea,d.DpiX,d.DpiY}).ToArray(),s.ViewOrigin,s.Spacing,s.IconSize });
        }
        public static List<DesktopPlacement> Positions(DesktopSnapshot s) { return s.Items.Select(i=>new DesktopPlacement {Id=i.Id,X=i.Position.X,Y=i.Position.Y}).ToList(); }
        public static string Stamp() { return DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"); }
        public static void LogError(Exception ex) { Save(Path.Combine(Data,"last-error.json"),new{Time=DateTime.Now.ToString("o"),Error=ex.ToString()}); }
        static bool AtPositions(DesktopSnapshot s, IEnumerable<DesktopPlacement> expected, int tolerance) {
            var actual=s.Items.ToDictionary(i=>i.Id,StringComparer.OrdinalIgnoreCase);
            return expected.All(p=>actual.ContainsKey(p.Id)&&Math.Abs(actual[p.Id].Position.X-p.X)<=tolerance&&Math.Abs(actual[p.Id].Position.Y-p.Y)<=tolerance);
        }
        public static string SaveCurrentLayout() {
            var current=DesktopShell.Capture();
            var previous=Rules();
            var learned=LayoutLearner.Learn(current,previous);
            LayoutPlanner.Build(current,learned);
            // Learning must never move icons or save a layout while it is being edited.
            var check=DesktopShell.Capture();
            if(Signature(current)!=Signature(check) || check.Items.Count!=current.Items.Count || !AtPositions(check,Positions(current),2))
                throw new InvalidOperationException("桌面排列或显示设置正在变化，请摆放完成后再保存。");
            string stamp=Stamp()+"-"+Guid.NewGuid().ToString("N").Substring(0,8);
            string backup=Path.Combine(Data,"rule-history",stamp+".json");
            Save(backup,new {Created=DateTime.Now.ToString("o"),PreviousRules=previous,NewRules=learned,Snapshot=current});
            Save(Path.Combine(Root,"rules.json"),learned);
            return "已保存：左侧 "+learned.SavedSides.Count(i=>i.Side=="left")+" 项、右侧 "+learned.SavedSides.Count(i=>i.Side=="right")+" 项、顶部 "+learned.Work.Length+" 项。\r\n图标位置未改动；以后整理会使用这套新规则。旧规则已备份。";
        }
        public static void AdoptBaseline() {
            var current=DesktopShell.Capture();
            var plan=LayoutPlanner.Build(current,Rules());
            if(!plan.Placements.All(p=>current.Items.Any(i=>i.Id==p.Id&&i.Position.X==p.X&&i.Position.Y==p.Y)))
                throw new InvalidOperationException("新规则与当前桌面不一致，未保存基准。");
            var baseline=new LayoutBackup {Created=DateTime.Now.ToString("o"),Signature=Signature(current),Snapshot=current};
            string undo=Path.Combine(Data,"undo.json");
            Directory.CreateDirectory(Path.Combine(Data,"history"));
            if(File.Exists(undo)) File.Copy(undo,Path.Combine(Data,"history",Stamp()+"-previous-baseline-undo.json"));
            Save(Path.Combine(Data,"baseline.json"),baseline);
            Save(undo,baseline);
        }
        private static DesktopSnapshot Verify(DesktopSnapshot before, IList<DesktopPlacement> expected) {
            DesktopSnapshot after=null;
            var elapsed=System.Diagnostics.Stopwatch.StartNew();
            int consecutiveMatches=0;
            // Explorer can accept coordinates immediately, then snap them to its physical
            // grid asynchronously. Confirm a settled layout rather than the first readback.
            for(int attempt=0;attempt<12;attempt++) {
                Thread.Sleep(250);
                after=DesktopShell.Capture();
                if(Signature(before)!=Signature(after)) throw new InvalidOperationException("整理过程中显示器设置发生了变化，请等屏幕稳定后重新整理。");
                if(!new HashSet<string>(before.Items.Select(i=>i.Id),StringComparer.OrdinalIgnoreCase).SetEquals(after.Items.Select(i=>i.Id)))
                    throw new InvalidOperationException("整理时桌面新增或移除了项目，请重新整理一次。");
                if(AtPositions(after,expected,2)) {
                    consecutiveMatches++;
                    if(elapsed.ElapsedMilliseconds>=2000 && consecutiveMatches>=3) {
                        LayoutPlanner.Validate(after,Positions(after));
                        return after;
                    }
                } else consecutiveMatches=0;
            }
            Save(Path.Combine(Data,"verification-mismatch.json"),new {Expected=expected,Actual=after});
            throw new InvalidOperationException("Windows 没有保留全部目标位置。原位置已备份，可使用撤销；请重试或查看诊断记录。");
        }
        public static string Arrange() {
            Directory.CreateDirectory(Data);
            var before=DesktopShell.Capture();
            var plan=LayoutPlanner.Build(before,Rules());
            if(AtPositions(before,plan.Placements,0)&&!before.AutoArrange) {
                Verify(before,plan.Placements);
                return "桌面已经整齐，无需移动。\r\n当前主屏共 "+before.Items.Count+" 个图标。";
            }
            var backup=new LayoutBackup {Created=DateTime.Now.ToString("o"),Signature=Signature(before),Snapshot=before};
            string history=Path.Combine(Data,"history",Stamp()+".json");
            Save(history,backup);
            Save(Path.Combine(Data,"undo.json"),backup);
            // Reject display/item changes before beginning any mutation.
            var check=DesktopShell.Capture();
            if(Signature(before)!=Signature(check)||!new HashSet<string>(before.Items.Select(i=>i.Id)).SetEquals(check.Items.Select(i=>i.Id))) throw new InvalidOperationException("桌面或显示器正在变化，请稍后重试。");
            DesktopShell.Apply(plan.Placements,true,before);
            var after=Verify(before,plan.Placements);
            Save(Path.Combine(Data,"last-result.json"),new {Success=true,Action="arrange",Time=DateTime.Now.ToString("o"),Plan=plan,Snapshot=after,Backup=history});
            return "已整理 "+after.Items.Count+" 个桌标，全部位于当前主屏。\r\n顶部工作入口："+plan.WorkCount+" 项；待整理区："+plan.TemporaryCount+" 项。";
        }
        public static string Undo() {
            string path=Path.Combine(Data,"undo.json");
            if(!File.Exists(path)) throw new InvalidOperationException("还没有可以撤销的整理记录。");
            var backup=Json.Deserialize<LayoutBackup>(File.ReadAllText(path));
            var current=DesktopShell.Capture();
            if(Signature(current)!=backup.Signature) throw new InvalidOperationException("当前显示器设置与上次整理时不同。请切回原来的显示器配置再撤销，或按当前主屏重新整理。");
            var previous=backup.Snapshot.Items.ToDictionary(i=>i.Id,StringComparer.OrdinalIgnoreCase);
            if(current.Items.Any(i=>!previous.ContainsKey(i.Id))) throw new InvalidOperationException("整理后又新增了桌面项目。为避免重叠，请先移走新增项目再撤销，或重新整理。");
            var positions=current.Items.Select(i=>new DesktopPlacement {Id=i.Id,X=previous[i.Id].Position.X,Y=previous[i.Id].Position.Y}).ToList();
            LayoutPlanner.Validate(current,positions);
            Save(Path.Combine(Data,"history",Stamp()+"-before-undo.json"),new LayoutBackup {Created=DateTime.Now.ToString("o"),Signature=Signature(current),Snapshot=current});
            DesktopShell.Apply(positions,true,current);
            var after=Verify(current,positions);
            Save(Path.Combine(Data,"last-result.json"),new {Success=true,Action="undo",Time=DateTime.Now.ToString("o"),Snapshot=after});
            return "已恢复上次整理前的位置。\r\n自动排列保持关闭，避免 Windows 立刻重新排序。";
        }
    }
    public sealed class DesktopPreview : Control {
        public DesktopSnapshot Snapshot;
        public HashSet<string> WorkIds=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string EmptyText;
        public DesktopPreview() { DoubleBuffered=true; ResizeRedraw=true; BackColor=AlignWindow.Surface; ForeColor=AlignWindow.Slate; }
        static GraphicsPath RoundedRect(float x,float y,float w,float h,float r) {
            var path=new GraphicsPath();
            float d=Math.Min(r*2,Math.Min(w,h));
            if(d<=0) { path.AddRectangle(new RectangleF(x,y,w,h)); return path; }
            path.AddArc(x,y,d,d,180,90); path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90); path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();
            return path;
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var client=ClientRectangle;
            using(var border=new Pen(AlignWindow.Line)) g.DrawRectangle(border,client.X,client.Y,client.Width-1,client.Height-1);
            if(Snapshot==null||Snapshot.Primary==null||Snapshot.Primary.Bounds==null) {
                TextRenderer.DrawText(g,String.IsNullOrEmpty(EmptyText)?"暂无桌面预览":EmptyText,Font,client,AlignWindow.Slate,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
                return;
            }
            var bounds=Snapshot.Primary.Bounds;
            const int pad=16;
            int aw=client.Width-pad*2, ah=client.Height-pad*2;
            if(bounds.Width<=0||bounds.Height<=0||aw<=0||ah<=0) return;
            double scale=Math.Min(aw/(double)bounds.Width,ah/(double)bounds.Height);
            int sw=Math.Max(1,(int)Math.Round(bounds.Width*scale)), sh=Math.Max(1,(int)Math.Round(bounds.Height*scale));
            int sx=client.X+(client.Width-sw)/2, sy=client.Y+(client.Height-sh)/2;
            using(var strip=new SolidBrush(AlignWindow.Line)) g.FillRectangle(strip,sx,sy,sw,sh);
            var work=Snapshot.Primary.WorkArea??bounds;
            int wx=sx+(int)Math.Round((work.Left-bounds.Left)*scale), wy=sy+(int)Math.Round((work.Top-bounds.Top)*scale);
            int ww=Math.Max(1,(int)Math.Round(work.Width*scale)), wh=Math.Max(1,(int)Math.Round(work.Height*scale));
            using(var paper=new SolidBrush(AlignWindow.Paper)) g.FillRectangle(paper,wx,wy,ww,wh);
            using(var outline=new Pen(AlignWindow.Line)) g.DrawRectangle(outline,sx,sy,sw-1,sh-1);
            if(Snapshot.Items==null) return;
            float icon=(float)Math.Max(3,Snapshot.IconSize*scale);
            float radius=icon*0.22f;
            foreach(var item in Snapshot.Items) {
                if(item==null||item.Position==null) continue;
                if(item.Position.X<bounds.Left||item.Position.Y<bounds.Top||item.Position.X>=bounds.Right||item.Position.Y>=bounds.Bottom) continue;
                float px=sx+(float)((item.Position.X-bounds.Left)*scale);
                float py=sy+(float)((item.Position.Y-bounds.Top)*scale);
                using(var path=RoundedRect(px,py,icon,icon,radius))
                using(var brush=new SolidBrush(WorkIds.Contains(item.Id)?AlignWindow.Mint:AlignWindow.Ink)) g.FillPath(brush,path);
            }
        }
    }
    public sealed class AlignWindow : Form {
        internal static readonly Color Ink=Color.FromArgb(0x1A,0x2E,0x3E);
        internal static readonly Color Mint=Color.FromArgb(0x6C,0xDA,0xB7);
        internal static readonly Color MintDark=Color.FromArgb(0x2E,0x9C,0x7A);
        internal static readonly Color Paper=Color.FromArgb(0xF3,0xF6,0xF8);
        internal static readonly Color Surface=Color.FromArgb(0xFF,0xFF,0xFF);
        internal static readonly Color Line=Color.FromArgb(0xD5,0xDE,0xE5);
        internal static readonly Color Slate=Color.FromArgb(0x5B,0x6B,0x78);
        internal static readonly Color Success=Color.FromArgb(0x1F,0x7A,0x5A);
        internal static readonly Color Error=Color.FromArgb(0xB3,0x26,0x1E);
        private Label screenInfo,countInfo,status;
        private Button arrange,undo,saveLayout;
        private DesktopPreview preview;
        static readonly HashSet<string> Installed=new HashSet<string>(FontFamily.Families.Select(f=>f.Name),StringComparer.OrdinalIgnoreCase);
        static Font Pick(float size,FontStyle style,params string[] families) {
            foreach(string name in families) if(Installed.Contains(name)) return new Font(name,size,style);
            return new Font("Microsoft YaHei UI",size,style);
        }
        static Font Body(float size) { return Pick(size,FontStyle.Regular,"HONOR Sans CN","Noto Sans SC","Microsoft YaHei UI"); }
        static Button MakeButton(string text,int x,bool primary) {
            var b=new Button {Text=text,Location=new Point(x,340),Size=new Size(184,44),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                Font=Pick(10.5f,FontStyle.Regular,"HONOR Sans CN Medium","Noto Sans SC Medium","Microsoft YaHei UI")};
            if(primary) {
                b.BackColor=Ink; b.ForeColor=Color.White;
                b.FlatAppearance.BorderColor=Ink;
                b.FlatAppearance.MouseOverBackColor=Color.FromArgb(0x26,0x3C,0x50);
                b.FlatAppearance.MouseDownBackColor=Color.FromArgb(0x12,0x20,0x2C);
            } else {
                b.BackColor=Surface; b.ForeColor=Ink;
                b.FlatAppearance.BorderColor=Line;
                b.FlatAppearance.MouseOverBackColor=Color.FromArgb(0xE8,0xEE,0xF2);
                b.FlatAppearance.MouseDownBackColor=Color.FromArgb(0xD8,0xE2,0xE8);
            }
            return b;
        }
        public AlignWindow(bool auto) {
            Text="align · 桌面归位";
            Font=Body(10);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(640,470);
            FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            BackColor=Paper;
            string iconPath=Path.Combine(LayoutService.Root,"align.ico");
            if(File.Exists(iconPath)) Icon=new Icon(iconPath);
            else Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var title=new Label {Text="align",Font=Installed.Contains("Segoe UI Variable Display Semib")?new Font("Segoe UI Variable Display Semib",22):Pick(20,FontStyle.Bold,"Segoe UI"),ForeColor=Ink,Location=new Point(24,18),AutoSize=true};
            screenInfo=new Label {ForeColor=Slate,Location=new Point(236,18),Size=new Size(380,36),TextAlign=ContentAlignment.BottomRight};
            preview=new DesktopPreview {Location=new Point(24,64),Size=new Size(592,236)};
            countInfo=new Label {ForeColor=Slate,Font=Body(9),Location=new Point(24,308),Size=new Size(592,20)};
            arrange=MakeButton("整理当前主屏",24,true);
            saveLayout=MakeButton("保存当前排列",228,false);
            undo=MakeButton("撤销上次整理",432,false);
            status=new Label {ForeColor=Slate,Location=new Point(24,396),Size=new Size(592,40),Text="手动摆好图标后点击“保存当前排列”，以后整理就按新的排列来。"};
            var guide=new LinkLabel {Text="查看使用说明",Location=new Point(24,440),AutoSize=true,LinkColor=Ink,ActiveLinkColor=MintDark,LinkBehavior=LinkBehavior.HoverUnderline};
            var footer=new Label {Text="打开面板不会自动整理；保存时不会移动图标。关闭窗口即退出。",ForeColor=Slate,Font=Body(9),Location=new Point(190,440),Size=new Size(426,22),TextAlign=ContentAlignment.MiddleRight};
            Controls.Add(title); Controls.Add(screenInfo); Controls.Add(preview); Controls.Add(countInfo);
            Controls.Add(arrange); Controls.Add(saveLayout); Controls.Add(undo);
            Controls.Add(status); Controls.Add(guide); Controls.Add(footer);
            arrange.Click+=(s,e)=>Execute("正在按主屏尺寸整理…",LayoutService.Arrange);
            undo.Click+=(s,e)=>Execute("正在恢复原位置…",LayoutService.Undo);
            saveLayout.Click+=(s,e)=>Execute("正在读取并保存当前排列…",LayoutService.SaveCurrentLayout);
            guide.LinkClicked+=(s,e)=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(LayoutService.Root,"使用说明.txt")){UseShellExecute=true});
            AutoScaleDimensions=new SizeF(96F,96F);
            PerformAutoScale();
            Shown+=(s,e)=> {RefreshInfo(); if(auto) BeginInvoke(new Action(()=>Execute("正在按主屏尺寸整理…",LayoutService.Arrange)));};
        }
        private void RefreshInfo() {
            try {
                var s=DesktopShell.Capture();
                screenInfo.Text=s.Primary.Bounds.Width+" × "+s.Primary.Bounds.Height+"，"+Math.Round(s.Primary.DpiX*100.0/96)+"% 缩放";
                countInfo.Text="主屏 "+s.Items.Count+" 个图标，"+s.Displays.Count+" 块活动显示器；绿色为顶部工作入口。";
                var work=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try {
                    var rules=LayoutService.Rules();
                    foreach(var name in rules.Work)
                        foreach(var item in s.Items)
                            if(!work.Contains(item.Id)&&LayoutPlanner.Matches(item,name)) {work.Add(item.Id);break;}
                    var sides=new HashSet<string>((rules.SavedSides??new SavedSidePlacement[0]).Where(p=>p!=null).Select(p=>p.Id),StringComparer.OrdinalIgnoreCase);
                    foreach(var item in s.Items) if(item.IsWorkShortcut&&!sides.Contains(item.Id)) work.Add(item.Id);
                } catch {}
                preview.WorkIds=work;
                preview.Snapshot=s;
                preview.EmptyText=null;
            } catch(Exception ex) {
                preview.Snapshot=null; preview.EmptyText=ex.Message;
                screenInfo.Text=""; countInfo.Text="";
            }
            preview.Invalidate();
        }
        private void Execute(string busyText, Func<string> action) {
            arrange.Enabled=undo.Enabled=saveLayout.Enabled=false;
            Cursor=Cursors.WaitCursor;
            status.Text=busyText; status.Refresh();
            try {status.Text=action();status.ForeColor=Success;}
            catch(Exception ex) {status.Text=ex.Message;status.ForeColor=Error;LayoutService.LogError(ex);}
            finally {arrange.Enabled=undo.Enabled=saveLayout.Enabled=true;Cursor=Cursors.Default;RefreshInfo();}
        }
    }
    public static class Program {
        [STAThread] public static int Main(string[] args) {
            try {
                if(args.Length>0) {
                    string mode=args[0];
                    bool needsOutput=mode=="--snapshot"||mode=="--plan"||mode=="--selftest"||mode=="--learn-plan";
                    if(needsOutput&&args.Length<2) {LayoutService.LogError(new InvalidOperationException("诊断模式 "+mode+" 缺少输出路径参数。"));return 2;}
                    switch(mode) {
                        case "--snapshot": LayoutService.Save(args[1],DesktopShell.Capture());return 0;
                        case "--plan": var s=DesktopShell.Capture();LayoutService.Save(args[1],new{Snapshot=s,Plan=LayoutPlanner.Build(s,LayoutService.Rules())});return 0;
                        case "--selftest": LayoutService.Save(args[1],new{Result=PlannerTests.Run(),Learning=LayoutLearningTests.Run()});return 0;
                        case "--learn-plan": var ls=DesktopShell.Capture();var r=LayoutLearner.Learn(ls,LayoutService.Rules());LayoutService.Save(args[1],new{Snapshot=ls,Rules=r,Plan=LayoutPlanner.Build(ls,r)});return 0;
                        case "--adopt-baseline": LayoutService.AdoptBaseline();return 0;
                    }
                }
                bool created;
                using(var mutex=new Mutex(true,"Local\\DesktopAlign.UI",out created)) {
                    if(!created) {MessageBox.Show("align 已经打开，请使用现有窗口。","align");return 0;}
                    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new AlignWindow(args.Contains("--arrange")));
                }
                return 0;
            } catch(Exception ex) { LayoutService.LogError(ex);if(args.Length==0)MessageBox.Show(ex.Message,"align");return 1; }
        }
    }
}
