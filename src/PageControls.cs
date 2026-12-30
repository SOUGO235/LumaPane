using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace LumaPane
{
    internal sealed partial class Shell
    {
        private string openingPage;
        private readonly Dictionary<int, Button> layerRates = new Dictionary<int, Button>();
        private static bool SupportsPage(string app) { return app == "codex" || app == "antigravity"; }
        private void SetupLayer()
        {
            Btn("LayerStart").Click += (s,e) =>
            {
                if (Profile.PageLayer) StopLayer(false);
                else StartLayer();
            };
            Btn("LayerStop").Click += (s,e) => StopLayer(true);
            Btn("LayerClassic").Click += (s,e) =>
            {
                if (suppress || !SupportsPage(AppId) || !Profile.PageOnly) return;
                bool hidden=Profile.Hidden;
                Profile.Shade=28; Profile.Area=18; Profile.Sidebar=56; Profile.Topbar=38;
                if (AppId=="codex") { Profile.ToolsOpacity=56; Profile.Bubble=54; }
                Profile.Composer=54; Profile.Blur=3;
                Profile.PageFps=30;
                DisplayBase();
                Retune(hidden);
            };
            foreach (int fps in new[] { 15, 24, 30, 45, 60 })
            {
                var button = new Button { Content=fps.ToString(), Style=StyleOf("Segment"),
                    Padding=new Thickness(2,6,2,6) };
                AutomationProperties.SetName(button, "动态壁纸帧率上限 " + fps + " 帧/秒");
                layerRates.Add(fps,button);
                Get<Panel>("LayerRates").Children.Add(button);
                button.Click += (s,e) =>
                {
                    if (suppress || !SupportsPage(AppId) || !Profile.PageOnly || Profile.PageFps==fps) return;
                    Profile.PageFps=fps;
                    DisplayLayerRate();
                    if (!isolated && Profile.PageLayer) manager.TunePage(AppId);
                    Changed();
                };
            }
            AddLayer("Shade", "壁纸遮罩", (p,n) => p.Shade=n);
            AddLayer("Area", "会话区底色", (p,n) => p.Area=n);
            AddLayer("Sidebar", "侧栏底色", (p,n) => p.Sidebar=n);
            AddLayer("Tools", "工具面板底色", (p,n) => p.ToolsOpacity=n);
            AddLayer("Topbar", "顶部栏底色", (p,n) => p.Topbar=n);
            AddLayer("Bubble", "用户气泡底色", (p,n) => p.Bubble=n);
            AddLayer("Composer", "输入框底色", (p,n) => p.Composer=n);
            AddLayer("Blur", "壁纸柔化", (p,n) => p.Blur=n);
        }

        private bool SupportsLayer(string name)
        {
            return SupportsPage(AppId) && (AppId=="codex" || (name!="Bubble" && name!="Tools"));
        }

        private void AddLayer(string name, string caption, Action<Profile,int> update)
        {
            var list=Get<StackPanel>("LayerLevels");
            bool blur=name=="Blur";
            var group = new DockPanel { Name="Layer"+name+"Heading", Margin=new Thickness(0,2,0,0) };
            var value = new TextBlock { Name="Layer"+name+"Value", Foreground=Paint("#345AD9"), FontWeight=FontWeights.SemiBold };
            DockPanel.SetDock(value,Dock.Right);
            group.Children.Add(value);
            group.Children.Add(new TextBlock { Text=caption, FontWeight=FontWeights.SemiBold });
            var range = new Slider { Name="Layer"+name+"Control", Maximum=blur?16:100, Minimum=0,
                SmallChange=1, LargeChange=blur?2:5, IsSnapToTickEnabled=true, Margin=new Thickness(0,1,0,6) };
            AutomationProperties.SetName(range,caption);
            Window.RegisterName(group.Name,group);
            Window.RegisterName(value.Name,value);
            Window.RegisterName(range.Name,range);
            list.Children.Add(group);
            list.Children.Add(range);
            range.ValueChanged += (s,e) =>
            {
                if (suppress || !Profile.PageOnly || !SupportsLayer(name)) return;
                bool hidden=Profile.Hidden;
                int n=(int)Math.Round(e.NewValue);
                update(Profile,n);
                value.Text=n + (blur?" px":"%");
                Retune(hidden);
            };
        }

        private void ShowLayer(string name, int value)
        {
            var slider=Get<Slider>("Layer"+name+"Control");
            var visible=SupportsLayer(name)?Visibility.Visible:Visibility.Collapsed;
            Get<DockPanel>("Layer"+name+"Heading").Visibility=slider.Visibility=visible;
            slider.Value=value;
            Text("Layer"+name+"Value").Text=value+(name=="Blur"?" px":"%");
        }

        private void DisplayLayerRate()
        {
            Text("LayerRateValue").Text=Profile.PageFps + " 帧/秒";
            foreach (var pair in layerRates)
            {
                bool selected=pair.Key==Profile.PageFps;
                Highlight(pair.Value,selected);
                AutomationProperties.SetItemStatus(pair.Value,selected?"已选中":"");
            }
        }

        private void Retune(bool wasHidden)
        {
            if (previewMode==0) previewMode=2;
            if (!isolated && Profile.PageLayer)
            {
                if (wasHidden!=Profile.Hidden) manager.Reconcile();
                else manager.TunePage(AppId);
            }
            DrawPreview();
            Changed();
            Indicate();
        }

        private void UpdateLayerStatus()
        {
            if (!SupportsPage(AppId)) return;
            bool open=openingPage==AppId;
            var launch=Btn("LayerStart");
            launch.IsEnabled=openingPage==null;
            launch.Content=open?"正在连接…":Profile.PageLayer?"断开分层":"分层启动";
            Btn("LayerStop").IsEnabled=!open;
            Text("LayerInfo").Text=open?"正在启动独立进程":Profile.PageLayer?"已连接 · 本机管道":
                Profile.PageOnly?"等待你重新启动":"把壁纸放在文字下方";
        }
        private void DisplayLayer()
        {
            bool available=SupportsPage(AppId);
            bool page=available && Profile.PageOnly;
            Get<StackPanel>("LayerRow").Visibility=available?Visibility.Visible:Visibility.Collapsed;
            Get<StackPanel>("LayerOptions").Visibility=page?Visibility.Visible:Visibility.Collapsed;
            if (!available) return;
            UpdateLayerStatus();
            if (!page) return;
            DisplayLayerRate();
            Get<DockPanel>("BaseRow").Visibility=Profile.BaseAllowed?Visibility.Visible:Visibility.Collapsed;
            Box("BaseMode").Visibility=Visibility.Collapsed;
            Get<StackPanel>("OverlayOptions").Visibility=Visibility.Collapsed;
            Get<StackPanel>("BaseOptions").Visibility=Visibility.Collapsed;
            Get<DockPanel>("LightRow").Visibility=Visibility.Collapsed;
            ShowLayer("Shade", Profile.Shade);
            ShowLayer("Area", Profile.Area);
            ShowLayer("Sidebar", Profile.Sidebar);
            ShowLayer("Tools", Profile.ToolsOpacity);
            ShowLayer("Topbar", Profile.Topbar);
            ShowLayer("Bubble", Profile.Bubble);
            ShowLayer("Composer", Profile.Composer);
            ShowLayer("Blur", Profile.Blur);
            if (previewMode==0) previewMode=2;
        }

        private async void StartLayer()
        {
            if (isolated || disposed || quitting || openingPage!=null || !SupportsPage(AppId)) return;
            string app=AppId, title=Name;
            if (MessageBox.Show(Window,"以页面分层模式启动 " + title + "？\n\n"+
                "请先保存工作并从系统托盘退出此客户端。LumaPane 将启动已签名的客户端，通过匿名调试管道给主页面添加壁纸和样式。\n\n" +
                "调试接口本身能访问会话。此功能仅设置样式、传入本机壁纸并检查是否生效，不读取聊天、截图或打开调试端口。动态背景需要额外编解码，客户端升级后可能失效。\n\n" +
                "每次使用都需由你启动。断开后可从原图标正常打开客户端。",
                "页面分层 · 实验功能", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)!=MessageBoxResult.Yes ||
                disposed || quitting || app!=AppId) return;
            openingPage=app;
            UpdateLayerStatus();
            PageStream connection=null;
            try
            {
                // The await resumes on the UI dispatcher. Never wait for the
                // dialog from a worker or hold the process launch lock over it.
                using (var choice = await Task.Run(() => new CodexPipe.LaunchChoice(app)))
                {
                    if (disposed || quitting || app != AppId) return;
                    bool confirmed = false;
                    if (choice.NeedsCompanionConsent)
                    {
                        confirmed = MessageBox.Show(Window,
                            "无法验证 Antigravity 本机页面服务 language_server.exe 的 Google 签名。文件可能已被修改。\n\n"+
                            "选择“否”可保留普通启动方式。仅当你了解并信任这份安装时，才继续向它的页面传入已选壁纸。\n\n是否继续？",
                            "页面服务签名未通过", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                            MessageBoxResult.No) == MessageBoxResult.Yes;
                        if (!confirmed || disposed || quitting || app != AppId) return;
                    }
                    connection = await Task.Run(() => PageStream.Connect(app, choice.Launch(confirmed), () => disposed || quitting));
                }
                if (disposed || quitting) { connection.Dispose(); return; }
                manager.ConnectPage(connection);
                connection=null;
                Changed();
                Save();
                if (app==AppId) { DisplayBase(); DrawPreview(); }
                Notify(title+" 已连接。选择壁纸并应用即可调整每一层。",5500);
            }
            catch(Exception ex)
            {
                if (connection!=null) connection.Dispose();
                string message=ex is InvalidOperationException || ex is FileNotFoundException ? ex.Message :
                    "连接超时或客户端未提供页面样式接口。请使用兼容模式。";
                Notify(message,9000);
            }
            finally
            {
                openingPage=null;
                if (!disposed) Indicate();
            }
        }

        private void StopLayer(bool normal)
        {
            if (disposed || !SupportsPage(AppId) || !Profile.PageOnly || openingPage==AppId) return;
            playRequest++;
            manager.EndPage(AppId,normal);
            if (!isolated) manager.Reconcile();
            DisplayBase();
            DrawPreview();
            Changed();
            Save();
            Indicate();
            Notify(normal?"已切回兼容模式。":"页面样式已移除，已保留壁纸和分层设置。");
        }

        private void PreviewFill(string name, string color, int opacity)
        {
            var fill=Get<Border>(name);
            fill.Background=Paint(color);
            fill.Opacity=opacity/100.0;
        }

        private void PreviewRegions(Grid demo, bool light)
        {
            // The left column owns the full height. The other three zones
            // share the remainder, with the two outer rows measured in %.
            var p=Profile;
            demo.ColumnDefinitions[0].Width=new GridLength(p.SidePercent,GridUnitType.Star);
            demo.ColumnDefinitions[1].Width=new GridLength(100-p.SidePercent,GridUnitType.Star);
            demo.RowDefinitions[0].Height=new GridLength(p.TopPercent,GridUnitType.Star);
            demo.RowDefinitions[1].Height=new GridLength(100-p.TopPercent-p.BottomPercent,GridUnitType.Star);
            demo.RowDefinitions[2].Height=new GridLength(p.BottomPercent,GridUnitType.Star);
            string color=light?"#F2F3F5":"#171A21";
            PreviewFill("RegionSideFill", color, p.RegionSide);
            PreviewFill("RegionTopFill", color, p.RegionTop);
            PreviewFill("RegionCenterFill", color, p.PanelOpacity);
            PreviewFill("RegionBottomFill", color, p.RegionBottom);
        }

        private void LayerPreview(bool page, bool useBase, bool light)
        {
            var a=Get<Border>("DemoArt");
            var demo=Get<Grid>("LayerDemo");
            var sample=Get<Panel>("Sample");
            demo.Visibility=page?Visibility.Visible:Visibility.Collapsed;
            var regions=Get<Grid>("RegionDemo");
            bool split=useBase && Profile.BaseRegions;
            regions.Visibility=split?Visibility.Visible:Visibility.Collapsed;
            if (split)
            {
                sample.Visibility=Visibility.Collapsed;
                PreviewRegions(regions,light);
            }
            Panel.SetZIndex(sample,page||useBase?2:0);
            bool tools=page && SupportsLayer("Tools");
            sample.Margin=page?new Thickness(62,10,tools?57:13,8):new Thickness(18,20,16,14);
            Text("SampleTitle").Margin=new Thickness(0,page?14:19,0,0);
            Text("SampleBody").Margin=new Thickness(0,page?3:7,0,0);
            int blur=page?Profile.Blur:useBase?Profile.Softness:0;
            var effect=a.Effect as BlurEffect;
            if (blur==0) a.Effect=null;
            else if (effect==null || effect.Radius!=blur)
                a.Effect=new BlurEffect { Radius=blur, RenderingBias=RenderingBias.Performance };
            if (!page) return;
            string fill=light?"#FFFFFF":"#131519";
            PreviewFill("LayerSide", fill, Profile.Sidebar);
            PreviewFill("LayerCenter", fill, Profile.Area);
            Get<Grid>("LayerTools").Visibility=tools?Visibility.Visible:Visibility.Collapsed;
            Get<Border>("LayerCenter").CornerRadius=new CornerRadius(0,0,tools?0:12,0);
            if (tools) PreviewFill("LayerToolsFill", fill, Profile.ToolsOpacity);
            PreviewFill("LayerTopbar", fill, Profile.Topbar);
            string panel=light?"F4F6F8":"1A1B21";
            var bubble=Get<Border>("LayerBubble");
            bubble.Visibility=AppId=="codex"?Visibility.Visible:Visibility.Collapsed;
            bubble.Background=Paint(String.Format("#{0:X2}", (Profile.Bubble*255+50)/100) + panel);
            Get<Border>("LayerInput").Background=Paint(String.Format("#{0:X2}", (Profile.Composer*255+50)/100) + panel);
            Get<Border>("LayerLine").Background=Paint(light?"#77373C4B":"#95EDEDF2");
            Text("LayerIcon").Foreground=Text("LayerPlus").Foreground=Paint(light?"#343946":"#DCE1E8");
        }
    }
}
