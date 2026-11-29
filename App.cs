using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;

static class Program
{
    static void Log(string s)
    {
        try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log"), DateTime.Now + " " + s + "\n"); }
        catch { }
    }

    [STAThread]
    static void Main()
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        Application app = new Application();
        app.DispatcherUnhandledException += (s, e) =>
        {
            Log("UI: " + e.Exception);
            MessageBox.Show(e.Exception.Message, "Hiba");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            Exception ex = e.ExceptionObject as Exception;
            Log("UNHANDLED: " + (ex != null ? ex.ToString() : "?"));
        };
        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            Log("TASK: " + e.Exception);
            e.SetObserved();
        };
        UiHost ui = new UiHost();
        app.Run(ui.Build());
    }
}

class Notify : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;
    protected void Raise(string n)
    {
        PropertyChangedEventHandler h = PropertyChanged;
        if (h != null) h(this, new PropertyChangedEventArgs(n));
    }
}

class ScrollState
{
    public double Target, Cur;
}

class Song : Notify
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string Dur { get; set; }
    public double DurSec { get; set; }
    public Brush Cover { get; set; }
    string artist = "", badge = "";
    public string Artist { get { return artist; } set { artist = value; Raise("Artist"); } }
    public string Badge { get { return badge; } set { badge = value; Raise("Badge"); } }
}

class LibItem : Notify
{
    static Brush Fz(Brush b) { b.Freeze(); return b; }
    static readonly Brush FavOn = Fz(new SolidColorBrush(Color.FromRgb(255, 92, 138)));
    static readonly Brush FavOff = Fz(new SolidColorBrush(Color.FromRgb(142, 148, 166)));

    public string Path { get; set; }
    public string FileName { get; set; }
    public string Id { get; set; }
    public string SizeText { get; set; }
    public long Size { get; set; }
    public double DurSec { get; set; }
    public DateTime Created { get; set; }
    public Brush Cover { get; set; }

    string title = "", artist = "", dur = "";
    bool fav, now;
    public string Title { get { return title; } set { title = value; Raise("Title"); } }
    public string Artist { get { return artist; } set { artist = value; Raise("Artist"); } }
    public string Dur { get { return dur; } set { dur = value; Raise("Dur"); } }
    public bool Fav
    {
        get { return fav; }
        set { fav = value; Raise("Fav"); Raise("FavGlyph"); Raise("FavBrush"); }
    }
    public string FavGlyph { get { return fav ? "\uEB52" : "\uEB51"; } }
    public Brush FavBrush { get { return fav ? FavOn : FavOff; } }
    public bool Now
    {
        get { return now; }
        set { now = value; Raise("Now"); Raise("NowVis"); }
    }
    public Visibility NowVis { get { return now ? Visibility.Visible : Visibility.Collapsed; } }
}

class PlayList
{
    public string Name { get; set; }
    public List<string> Files = new List<string>();
    public bool Special;
    public PlayList(string n) { Name = n; }
    public string Glyph { get { return Special ? "❤" : "🎵"; } }
    public string CountText { get { return Files.Count + " szám"; } }
}

class UiHost
{
    const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Youtube Music Downloader Player' Width='1180' Height='760' MinWidth='980' MinHeight='640'
        WindowStartupLocation='CenterScreen' FontFamily='Segoe UI Variable Display, Segoe UI' FontSize='13'
        Background='{DynamicResource WinBg}' Foreground='{DynamicResource Text}' AllowDrop='True'>
  <Window.Resources>
    <SolidColorBrush x:Key='WinBg' Color='#14182B'/>
    <SolidColorBrush x:Key='Text' Color='#F2F4F8'/>
    <SolidColorBrush x:Key='SubText' Color='#A9B0C0'/>
    <SolidColorBrush x:Key='Card' Color='#22FFFFFF'/>
    <SolidColorBrush x:Key='CardBorder' Color='#44FFFFFF'/>
    <SolidColorBrush x:Key='Hover' Color='#26FFFFFF'/>
    <SolidColorBrush x:Key='Sub' Color='#12FFFFFF'/>
    <SolidColorBrush x:Key='Sel' Color='#557C9CFF'/>
    <SolidColorBrush x:Key='Accent' Color='#8AB4FF'/>
    <SolidColorBrush x:Key='AccentGrad' Color='#8AB4FF'/>
    <SolidColorBrush x:Key='OnAccent' Color='#101218'/>
    <SolidColorBrush x:Key='OvlCard' Color='#252A44'/>
    <SolidColorBrush x:Key='Orb1' Color='#308AB4FF'/>
    <SolidColorBrush x:Key='Orb2' Color='#30B07CFF'/>
    <SolidColorBrush x:Key='Orb3' Color='#3033D6C0'/>

    <Style x:Key='GlassCard' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource Card}'/>
      <Setter Property='BorderBrush' Value='{DynamicResource CardBorder}'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='CornerRadius' Value='26'/>
    </Style>

    <Style TargetType='Button'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Padding' Value='16,9'/>
      <Setter Property='Margin' Value='4'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='b' CornerRadius='14' Background='{DynamicResource Card}'
                    BorderBrush='{DynamicResource CardBorder}' BorderThickness='1' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='b' Property='Opacity' Value='0.7'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter Property='Opacity' Value='0.4'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='AccentBtn' TargetType='Button'>
      <Setter Property='Foreground' Value='{DynamicResource OnAccent}'/>
      <Setter Property='FontWeight' Value='SemiBold'/>
      <Setter Property='Padding' Value='18,9'/>
      <Setter Property='Margin' Value='4'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='b' CornerRadius='14' Background='{DynamicResource AccentGrad}' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Opacity' Value='0.88'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='b' Property='Opacity' Value='0.7'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter Property='Opacity' Value='0.4'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='PlayBtn' TargetType='Button'>
      <Setter Property='Foreground' Value='{DynamicResource OnAccent}'/>
      <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
      <Setter Property='FontSize' Value='20'/>
      <Setter Property='Margin' Value='10,0'/>
      <Setter Property='Width' Value='56'/>
      <Setter Property='Height' Value='56'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='b' CornerRadius='28' Background='{DynamicResource AccentGrad}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Opacity' Value='0.88'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='b' Property='Opacity' Value='0.7'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='IconBtn' TargetType='Button'>
      <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
      <Setter Property='FontSize' Value='15'/>
      <Setter Property='Foreground' Value='{DynamicResource SubText}'/>
      <Setter Property='Width' Value='36'/>
      <Setter Property='Height' Value='36'/>
      <Setter Property='Margin' Value='1,0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='b' CornerRadius='18' Background='Transparent'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='b' Property='Opacity' Value='0.6'/>
              </Trigger>
              <Trigger Property='IsEnabled' Value='False'>
                <Setter Property='Opacity' Value='0.35'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='CtrlBtn' TargetType='Button' BasedOn='{StaticResource IconBtn}'>
      <Setter Property='FontSize' Value='17'/>
      <Setter Property='Width' Value='42'/>
      <Setter Property='Height' Value='42'/>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
    </Style>

    <Style x:Key='CtrlToggle' TargetType='ToggleButton'>
      <Setter Property='FontFamily' Value='Segoe MDL2 Assets'/>
      <Setter Property='FontSize' Value='17'/>
      <Setter Property='Foreground' Value='{DynamicResource SubText}'/>
      <Setter Property='Width' Value='42'/>
      <Setter Property='Height' Value='42'/>
      <Setter Property='Margin' Value='1,0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ToggleButton'>
            <Border x:Name='b' CornerRadius='21' Background='Transparent'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
              </Trigger>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Sel}'/>
                <Setter Property='Foreground' Value='{DynamicResource Accent}'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='NavBtn' TargetType='ToggleButton'>
      <Setter Property='Foreground' Value='{DynamicResource SubText}'/>
      <Setter Property='FontSize' Value='14'/>
      <Setter Property='Margin' Value='0,3'/>
      <Setter Property='Padding' Value='16,11'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ToggleButton'>
            <Grid>
              <Border x:Name='b' CornerRadius='15' Background='Transparent' Padding='{TemplateBinding Padding}'>
                <ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center'/>
              </Border>
              <Border x:Name='bar' Width='4' Height='20' CornerRadius='2' HorizontalAlignment='Left'
                      VerticalAlignment='Center' Margin='4,0,0,0' Background='{DynamicResource Accent}' Visibility='Collapsed'/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
              </Trigger>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Sel}'/>
                <Setter TargetName='bar' Property='Visibility' Value='Visible'/>
                <Setter Property='Foreground' Value='{DynamicResource Text}'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='ChoiceBtn' TargetType='ToggleButton'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Padding' Value='20,16'/>
      <Setter Property='Margin' Value='0,0,0,10'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ToggleButton'>
            <Border x:Name='b' CornerRadius='20' Background='{DynamicResource Sub}'
                    BorderBrush='{DynamicResource CardBorder}' BorderThickness='2' Padding='{TemplateBinding Padding}'>
              <ContentPresenter/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
              </Trigger>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Sel}'/>
                <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType='ToggleButton'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Padding' Value='16,9'/>
      <Setter Property='Margin' Value='4'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ToggleButton'>
            <Border x:Name='b' CornerRadius='14' Background='{DynamicResource Card}'
                    BorderBrush='{DynamicResource CardBorder}' BorderThickness='1' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
              </Trigger>
              <Trigger Property='IsChecked' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Sel}'/>
                <Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType='TextBox'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='CaretBrush' Value='{DynamicResource Text}'/>
      <Setter Property='Padding' Value='16,0'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='TextBox'>
            <Border CornerRadius='15' Background='{DynamicResource Sub}'
                    BorderBrush='{DynamicResource CardBorder}' BorderThickness='1'>
              <Grid>
                <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='Center'/>
                <TextBlock x:Name='hint' Text='{TemplateBinding Tag}' Foreground='{DynamicResource SubText}'
                           Margin='18,0,0,0' VerticalAlignment='Center' IsHitTestVisible='False' Visibility='Collapsed'/>
              </Grid>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='Text' Value=''>
                <Setter TargetName='hint' Property='Visibility' Value='Visible'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='10'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Grid Background='Transparent'>
              <Track x:Name='PART_Track' IsDirectionReversed='True'>
                <Track.DecreaseRepeatButton>
                  <RepeatButton Command='ScrollBar.PageUpCommand'>
                    <RepeatButton.Template>
                      <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                    </RepeatButton.Template>
                  </RepeatButton>
                </Track.DecreaseRepeatButton>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='Thumb'>
                        <Border CornerRadius='4' Margin='2,0' Background='{DynamicResource SubText}' Opacity='0.45'/>
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
                <Track.IncreaseRepeatButton>
                  <RepeatButton Command='ScrollBar.PageDownCommand'>
                    <RepeatButton.Template>
                      <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                    </RepeatButton.Template>
                  </RepeatButton>
                </Track.IncreaseRepeatButton>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType='Slider'>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Slider'>
            <Grid Height='22' Background='Transparent'>
              <Border Height='5' CornerRadius='3' Background='{DynamicResource Hover}' VerticalAlignment='Center'/>
              <Track x:Name='PART_Track'>
                <Track.DecreaseRepeatButton>
                  <RepeatButton Command='Slider.DecreaseLarge'>
                    <RepeatButton.Template>
                      <ControlTemplate TargetType='RepeatButton'>
                        <Border Height='5' CornerRadius='3' Background='{DynamicResource AccentGrad}' VerticalAlignment='Center'/>
                      </ControlTemplate>
                    </RepeatButton.Template>
                  </RepeatButton>
                </Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton>
                  <RepeatButton Command='Slider.IncreaseLarge'>
                    <RepeatButton.Template>
                      <ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>
                    </RepeatButton.Template>
                  </RepeatButton>
                </Track.IncreaseRepeatButton>
                <Track.Thumb>
                  <Thumb>
                    <Thumb.Template>
                      <ControlTemplate TargetType='Thumb'>
                        <Ellipse Width='15' Height='15' Fill='White' Stroke='{DynamicResource Accent}' StrokeThickness='3'/>
                      </ControlTemplate>
                    </Thumb.Template>
                  </Thumb>
                </Track.Thumb>
              </Track>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType='ListBox'>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/>
      <Setter Property='VirtualizingPanel.ScrollUnit' Value='Pixel'/>
    </Style>

    <Style TargetType='ListBoxItem'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Padding' Value='8,7'/>
      <Setter Property='Margin' Value='0,2,6,2'/>
      <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ListBoxItem'>
            <Border x:Name='b' CornerRadius='18' Background='Transparent' Padding='{TemplateBinding Padding}'>
              <ContentPresenter/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/>
              </Trigger>
              <Trigger Property='IsSelected' Value='True'>
                <Setter TargetName='b' Property='Background' Value='{DynamicResource Sel}'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <DataTemplate x:Key='TplPl'>
      <Grid Margin='4,3'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
        </Grid.ColumnDefinitions>
        <Border Width='42' Height='42' CornerRadius='13' Background='{DynamicResource Hover}'>
          <TextBlock Text='{Binding Glyph}' FontSize='18' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <StackPanel Grid.Column='1' Margin='12,0,0,0' VerticalAlignment='Center'>
          <TextBlock Text='{Binding Name}' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
          <TextBlock Text='{Binding CountText}' FontSize='11' Foreground='{DynamicResource SubText}'/>
        </StackPanel>
      </Grid>
    </DataTemplate>

    <DataTemplate x:Key='TplSearch'>
      <Grid Margin='2,0'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='96'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <Grid Width='52' Height='52'>
          <Border CornerRadius='13' Background='{DynamicResource Sel}'>
            <TextBlock Text='♪' FontSize='22' Foreground='{DynamicResource Accent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <Border CornerRadius='13' Background='{Binding Cover}'/>
        </Grid>
        <StackPanel Grid.Column='1' Margin='14,0' VerticalAlignment='Center'>
          <TextBlock Text='{Binding Title}' FontWeight='SemiBold' FontSize='14' TextTrimming='CharacterEllipsis'/>
          <TextBlock Text='{Binding Artist}' Foreground='{DynamicResource SubText}' FontSize='12' TextTrimming='CharacterEllipsis' Margin='0,2,0,0'/>
        </StackPanel>
        <StackPanel Grid.Column='2' VerticalAlignment='Center'>
          <TextBlock Text='{Binding Dur}' HorizontalAlignment='Right' Foreground='{DynamicResource SubText}'/>
          <TextBlock Text='{Binding Badge}' HorizontalAlignment='Right' FontSize='11' Foreground='{DynamicResource Accent}' Margin='0,2,0,0'/>
        </StackPanel>
        <StackPanel Grid.Column='3' Orientation='Horizontal' VerticalAlignment='Center' Margin='6,0,0,0'>
          <Button Style='{StaticResource IconBtn}' Tag='prev' Content='&#xE768;' ToolTip='Előnézet (20 mp)'/>
          <Button Style='{StaticResource IconBtn}' Tag='dl' Content='&#xE896;' ToolTip='Letöltés'/>
          <Button Style='{StaticResource IconBtn}' Tag='add' Content='&#xE710;' ToolTip='Letöltés és hozzáadás listához'/>
        </StackPanel>
      </Grid>
    </DataTemplate>

    <DataTemplate x:Key='TplLib'>
      <Grid Margin='2,0'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='80'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <Grid Width='52' Height='52'>
          <Border CornerRadius='13' Background='{DynamicResource Sel}'>
            <TextBlock Text='♪' FontSize='22' Foreground='{DynamicResource Accent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <Border CornerRadius='13' Background='{Binding Cover}'/>
          <Border CornerRadius='13' Background='#99000000' Visibility='{Binding NowVis}'>
            <TextBlock Text='&#xE767;' FontFamily='Segoe MDL2 Assets' FontSize='18' Foreground='White' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
        </Grid>
        <StackPanel Grid.Column='1' Margin='14,0' VerticalAlignment='Center'>
          <TextBlock Text='{Binding Title}' FontWeight='SemiBold' FontSize='14' TextTrimming='CharacterEllipsis'/>
          <TextBlock Text='{Binding Artist}' Foreground='{DynamicResource SubText}' FontSize='12' TextTrimming='CharacterEllipsis' Margin='0,2,0,0'/>
        </StackPanel>
        <StackPanel Grid.Column='2' VerticalAlignment='Center'>
          <TextBlock Text='{Binding Dur}' HorizontalAlignment='Right' Foreground='{DynamicResource SubText}'/>
          <TextBlock Text='{Binding SizeText}' HorizontalAlignment='Right' FontSize='11' Foreground='{DynamicResource SubText}' Opacity='0.7' Margin='0,2,0,0'/>
        </StackPanel>
        <StackPanel Grid.Column='3' Orientation='Horizontal' VerticalAlignment='Center' Margin='6,0,0,0'>
          <Button Style='{StaticResource IconBtn}' Tag='fav' Content='{Binding FavGlyph}' Foreground='{Binding FavBrush}' ToolTip='Kedvenc'/>
          <Button Style='{StaticResource IconBtn}' Tag='add' Content='&#xE710;' ToolTip='Hozzáadás listához'/>
        </StackPanel>
      </Grid>
    </DataTemplate>

    <DataTemplate x:Key='TplRem'>
      <Grid Margin='2,0'>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='Auto'/>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='80'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <Grid Width='52' Height='52'>
          <Border CornerRadius='13' Background='{DynamicResource Sel}'>
            <TextBlock Text='♪' FontSize='22' Foreground='{DynamicResource Accent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <Border CornerRadius='13' Background='{Binding Cover}'/>
          <Border CornerRadius='13' Background='#99000000' Visibility='{Binding NowVis}'>
            <TextBlock Text='&#xE767;' FontFamily='Segoe MDL2 Assets' FontSize='18' Foreground='White' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
        </Grid>
        <StackPanel Grid.Column='1' Margin='14,0' VerticalAlignment='Center'>
          <TextBlock Text='{Binding Title}' FontWeight='SemiBold' FontSize='14' TextTrimming='CharacterEllipsis'/>
          <TextBlock Text='{Binding Artist}' Foreground='{DynamicResource SubText}' FontSize='12' TextTrimming='CharacterEllipsis' Margin='0,2,0,0'/>
        </StackPanel>
        <StackPanel Grid.Column='2' VerticalAlignment='Center'>
          <TextBlock Text='{Binding Dur}' HorizontalAlignment='Right' Foreground='{DynamicResource SubText}'/>
          <TextBlock Text='{Binding SizeText}' HorizontalAlignment='Right' FontSize='11' Foreground='{DynamicResource SubText}' Opacity='0.7' Margin='0,2,0,0'/>
        </StackPanel>
        <StackPanel Grid.Column='3' Orientation='Horizontal' VerticalAlignment='Center' Margin='6,0,0,0'>
          <Button Style='{StaticResource IconBtn}' Tag='fav' Content='{Binding FavGlyph}' Foreground='{Binding FavBrush}' ToolTip='Kedvenc'/>
          <Button Style='{StaticResource IconBtn}' Tag='rem' Content='&#xE711;' ToolTip='Eltávolítás'/>
        </StackPanel>
      </Grid>
    </DataTemplate>
  </Window.Resources>

  <Grid>
    <Ellipse Width='680' Height='680' HorizontalAlignment='Left' VerticalAlignment='Top'
             Margin='-240,-280,0,0' Fill='{DynamicResource Orb1}' IsHitTestVisible='False'/>
    <Ellipse Width='760' Height='760' HorizontalAlignment='Right' VerticalAlignment='Bottom'
             Margin='0,0,-260,-300' Fill='{DynamicResource Orb2}' IsHitTestVisible='False'/>
    <Ellipse Width='520' Height='520' HorizontalAlignment='Right' VerticalAlignment='Top'
             Margin='0,-200,-140,0' Fill='{DynamicResource Orb3}' IsHitTestVisible='False'/>

    <Grid x:Name='mainGrid'>
    <Grid.RowDefinitions>
      <RowDefinition Height='*'/>
      <RowDefinition Height='Auto'/>
    </Grid.RowDefinitions>

    <Grid Grid.Row='0'>
      <Grid.ColumnDefinitions>
        <ColumnDefinition Width='236'/>
        <ColumnDefinition Width='*'/>
      </Grid.ColumnDefinitions>

      <Border Style='{StaticResource GlassCard}' Margin='14,14,7,7'>
        <DockPanel Margin='14'>
          <Border DockPanel.Dock='Bottom' Background='{DynamicResource Sub}' CornerRadius='18' Padding='16,13' Margin='0,10,0,0'>
            <StackPanel>
              <TextBlock x:Name='tbSideTitle' Text='TÁRHELY' FontSize='10' FontWeight='SemiBold' Foreground='{DynamicResource SubText}'/>
              <TextBlock x:Name='tbSideStore' Text='–' FontSize='17' FontWeight='SemiBold' Margin='0,3,0,0'/>
              <TextBlock x:Name='tbSideCount' Text='' FontSize='11' Foreground='{DynamicResource SubText}'/>
              <TextBlock x:Name='tbSideDl' Text='' FontSize='11' Foreground='{DynamicResource Accent}' Margin='0,7,0,0' Visibility='Collapsed'/>
            </StackPanel>
          </Border>
          <StackPanel>
            <StackPanel Orientation='Horizontal' Margin='8,10,6,24'>
              <Border Width='44' Height='44' CornerRadius='15' Background='{DynamicResource AccentGrad}'>
                <TextBlock Text='♪' FontSize='24' FontWeight='Bold' Foreground='{DynamicResource OnAccent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
              </Border>
              <StackPanel Margin='12,0,0,0' VerticalAlignment='Center'>
                <TextBlock Text='YT Music' FontSize='19' FontWeight='SemiBold'/>
                <TextBlock x:Name='tbSub' Text='Downloader Player' FontSize='11' Foreground='{DynamicResource SubText}'/>
              </StackPanel>
            </StackPanel>
            <ToggleButton x:Name='navSearch' Style='{StaticResource NavBtn}'>
              <StackPanel Orientation='Horizontal'><TextBlock Text='🔍' Width='32'/><TextBlock Text='Keresés'/></StackPanel>
            </ToggleButton>
            <ToggleButton x:Name='navLib' Style='{StaticResource NavBtn}'>
              <StackPanel Orientation='Horizontal'><TextBlock Text='💿' Width='32'/><TextBlock Text='Könyvtár'/></StackPanel>
            </ToggleButton>
            <ToggleButton x:Name='navLists' Style='{StaticResource NavBtn}'>
              <StackPanel Orientation='Horizontal'><TextBlock Text='📃' Width='32'/><TextBlock Text='Listák'/></StackPanel>
            </ToggleButton>
            <ToggleButton x:Name='navQueue' Style='{StaticResource NavBtn}'>
              <StackPanel Orientation='Horizontal'><TextBlock Text='🎶' Width='32'/><TextBlock Text='Sor'/></StackPanel>
            </ToggleButton>
            <ToggleButton x:Name='navSet' Style='{StaticResource NavBtn}'>
              <StackPanel Orientation='Horizontal'><TextBlock Text='⚙' Width='32'/><TextBlock Text='Beállítások'/></StackPanel>
            </ToggleButton>
          </StackPanel>
        </DockPanel>
      </Border>

      <Grid Grid.Column='1'>
        <Border x:Name='pgSearch' Style='{StaticResource GlassCard}' Margin='7,14,14,7'>
          <Grid Margin='26,22,26,20'>
            <Grid.RowDefinitions>
              <RowDefinition Height='Auto'/>
              <RowDefinition Height='Auto'/>
              <RowDefinition Height='*'/>
              <RowDefinition Height='Auto'/>
            </Grid.RowDefinitions>
            <StackPanel Margin='0,0,0,14'>
              <TextBlock Text='Keresés' FontSize='28' FontWeight='SemiBold'/>
              <TextBlock Text='YouTube Music – előnézet, letöltés, listákba rendezés' Foreground='{DynamicResource SubText}' Margin='0,2,0,0'/>
            </StackPanel>
            <Grid Grid.Row='1' Margin='0,0,0,14'>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='Auto'/>
              </Grid.ColumnDefinitions>
              <TextBox x:Name='tbQuery' Height='46' VerticalContentAlignment='Center' Tag='Keress dalra, előadóra vagy albumra...'/>
              <Button x:Name='btnSearch' Grid.Column='1' Content='Keresés' Height='46' Margin='10,0,0,0' Style='{StaticResource AccentBtn}'/>
            </Grid>
            <Grid Grid.Row='2'>
              <ListBox x:Name='lbResults' SelectionMode='Extended'/>
              <StackPanel x:Name='spEmpty' VerticalAlignment='Center' HorizontalAlignment='Center' Width='520'>
                <TextBlock Text='🎧' FontSize='56' HorizontalAlignment='Center'/>
                <TextBlock Text='Keress rá bármire a YouTube Musicon' FontSize='19' FontWeight='SemiBold' HorizontalAlignment='Center' Margin='0,10,0,4'/>
                <TextBlock Text='Dalok, előadók, albumok – hallgasd meg az első 20 mp-et, majd töltsd le.' Foreground='{DynamicResource SubText}' HorizontalAlignment='Center' TextWrapping='Wrap' TextAlignment='Center'/>
                <StackPanel x:Name='spHistory' Margin='0,28,0,0'>
                  <Grid>
                    <TextBlock Text='LEGUTÓBBI KERESÉSEK' FontSize='10' FontWeight='SemiBold' Foreground='{DynamicResource SubText}' VerticalAlignment='Center'/>
                    <Button x:Name='btnClearHist' Content='törlés' HorizontalAlignment='Right' Padding='10,3' FontSize='11' Margin='0'/>
                  </Grid>
                  <WrapPanel x:Name='wpHist' Margin='0,10,0,0'/>
                </StackPanel>
              </StackPanel>
            </Grid>
            <Grid Grid.Row='3' Margin='0,12,0,0'>
              <StackPanel Orientation='Horizontal'>
                <Button x:Name='btnDlSel' Content='⬇  Kijelöltek letöltése' Style='{StaticResource AccentBtn}' Margin='0,4,8,4'/>
                <Button x:Name='btnAddSel' Content='➕  Letöltés és hozzáadás listához'/>
                <TextBlock x:Name='tbSelInfo' Foreground='{DynamicResource SubText}' VerticalAlignment='Center' Margin='8,0,0,0'/>
              </StackPanel>
              <TextBlock Text='Több szám: Ctrl / Shift + kattintás' Foreground='{DynamicResource SubText}' FontSize='11' HorizontalAlignment='Right' VerticalAlignment='Center'/>
            </Grid>
          </Grid>
        </Border>

        <Border x:Name='pgLib' Style='{StaticResource GlassCard}' Margin='7,14,14,7' Visibility='Collapsed'>
          <Grid Margin='26,22,26,20'>
            <Grid.RowDefinitions>
              <RowDefinition Height='Auto'/>
              <RowDefinition Height='Auto'/>
              <RowDefinition Height='*'/>
              <RowDefinition Height='Auto'/>
            </Grid.RowDefinitions>
            <StackPanel Margin='0,0,0,14'>
              <TextBlock Text='Könyvtár' FontSize='28' FontWeight='SemiBold'/>
              <TextBlock x:Name='tbLibStats' Foreground='{DynamicResource SubText}' Margin='0,2,0,0'/>
            </StackPanel>
            <Grid Grid.Row='1' Margin='0,0,0,12'>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='Auto'/>
              </Grid.ColumnDefinitions>
              <TextBox x:Name='tbFilter' Height='42' VerticalContentAlignment='Center' Tag='Szűrés cím vagy előadó szerint...'/>
              <StackPanel Grid.Column='1' Orientation='Horizontal' Margin='6,0,0,0'>
                <Button x:Name='btnSort' Content='⇅  Név' Height='42'/>
                <Button x:Name='btnRefresh' Content='⟳' Height='42' ToolTip='Frissítés'/>
                <Button x:Name='btnOpenFolder' Content='📁' Height='42' ToolTip='Zenék mappája'/>
              </StackPanel>
            </Grid>
            <Grid Grid.Row='2'>
              <ListBox x:Name='lbLib' SelectionMode='Extended'/>
              <TextBlock x:Name='tbLibEmpty' Foreground='{DynamicResource SubText}' FontSize='15' TextAlignment='Center' TextWrapping='Wrap'
                         HorizontalAlignment='Center' VerticalAlignment='Center' Width='420' IsHitTestVisible='False'/>
            </Grid>
            <WrapPanel Grid.Row='3' Margin='0,12,0,0'>
              <Button x:Name='btnLibPlay' Content='▶  Lejátszás' Style='{StaticResource AccentBtn}'/>
              <Button x:Name='btnLibNext' Content='⏭  Következő'/>
              <Button x:Name='btnLibQueue' Content='🎶  Sorba'/>
              <Button x:Name='btnLibAdd' Content='➕  Listához'/>
              <Button x:Name='btnLibDel' Content='🗑  Törlés'/>
            </WrapPanel>
          </Grid>
        </Border>

        <Border x:Name='pgLists' Style='{StaticResource GlassCard}' Margin='7,14,14,7' Visibility='Collapsed'>
          <Grid Margin='26,22,26,20'>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width='290'/>
              <ColumnDefinition Width='*'/>
            </Grid.ColumnDefinitions>
            <Grid Margin='0,0,20,0'>
              <Grid.RowDefinitions>
                <RowDefinition Height='Auto'/>
                <RowDefinition Height='*'/>
                <RowDefinition Height='Auto'/>
              </Grid.RowDefinitions>
              <TextBlock Text='Listák' FontSize='28' FontWeight='SemiBold' Margin='0,0,0,14'/>
              <ListBox x:Name='lbLists' Grid.Row='1' ItemTemplate='{StaticResource TplPl}'/>
              <Button x:Name='btnNewList' Grid.Row='2' Content='➕  Új lista' Style='{StaticResource AccentBtn}' Margin='0,12,0,0'/>
            </Grid>
            <Grid Grid.Column='1'>
              <Grid.RowDefinitions>
                <RowDefinition Height='Auto'/>
                <RowDefinition Height='*'/>
                <RowDefinition Height='Auto'/>
              </Grid.RowDefinitions>
              <StackPanel Margin='0,6,0,14'>
                <TextBlock x:Name='tbListName' FontSize='22' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
                <TextBlock x:Name='tbListStats' Foreground='{DynamicResource SubText}' Margin='0,2,0,0'/>
              </StackPanel>
              <Grid Grid.Row='1'>
                <ListBox x:Name='lbListTracks' SelectionMode='Extended' ItemTemplate='{StaticResource TplRem}'/>
                <TextBlock x:Name='tbListEmpty' Text='A lista üres – a Könyvtárban a ＋ gombbal adhatsz hozzá számokat.'
                           Foreground='{DynamicResource SubText}' FontSize='15' TextAlignment='Center' TextWrapping='Wrap'
                           HorizontalAlignment='Center' VerticalAlignment='Center' Width='360' IsHitTestVisible='False'/>
              </Grid>
              <WrapPanel Grid.Row='2' Margin='0,12,0,0'>
                <Button x:Name='btnPlayList' Content='▶  Lejátszás' Style='{StaticResource AccentBtn}'/>
                <Button x:Name='btnShufList' Content='🔀  Keverve'/>
                <Button x:Name='btnRenList' Content='✏  Átnevezés'/>
                <Button x:Name='btnDelList' Content='🗑  Lista törlése'/>
              </WrapPanel>
            </Grid>
          </Grid>
        </Border>

        <Border x:Name='pgQueue' Style='{StaticResource GlassCard}' Margin='7,14,14,7' Visibility='Collapsed'>
          <Grid Margin='26,22,26,20'>
            <Grid.RowDefinitions>
              <RowDefinition Height='Auto'/>
              <RowDefinition Height='*'/>
              <RowDefinition Height='Auto'/>
            </Grid.RowDefinitions>
            <StackPanel Margin='0,0,0,14'>
              <TextBlock Text='Lejátszási sor' FontSize='28' FontWeight='SemiBold'/>
              <TextBlock x:Name='tbQueueStats' Foreground='{DynamicResource SubText}' Margin='0,2,0,0'/>
            </StackPanel>
            <Grid Grid.Row='1'>
              <ListBox x:Name='lbQueue' SelectionMode='Single' ItemTemplate='{StaticResource TplRem}'/>
              <TextBlock x:Name='tbQueueEmpty' Text='A sor üres. A Könyvtárban a „Következő” és a „Sorba” gombbal adhatsz hozzá számokat.'
                         Foreground='{DynamicResource SubText}' FontSize='15' TextAlignment='Center' TextWrapping='Wrap'
                         HorizontalAlignment='Center' VerticalAlignment='Center' Width='380' IsHitTestVisible='False'/>
            </Grid>
            <WrapPanel Grid.Row='2' Margin='0,12,0,0'>
              <Button x:Name='btnQSave' Content='💾  Mentés listaként' Style='{StaticResource AccentBtn}'/>
              <Button x:Name='btnQClear' Content='🧹  Sor ürítése'/>
            </WrapPanel>
          </Grid>
        </Border>

        <Border x:Name='pgSet' Style='{StaticResource GlassCard}' Margin='7,14,14,7' Visibility='Collapsed'>
          <ScrollViewer VerticalScrollBarVisibility='Auto'>
            <StackPanel Margin='26,22,26,22'>
              <TextBlock Text='Beállítások' FontSize='28' FontWeight='SemiBold' Margin='0,0,0,16'/>

              <Border Background='{DynamicResource Sub}' CornerRadius='20' Padding='20' Margin='0,0,0,12'>
                <StackPanel>
                  <TextBlock Text='Megjelenés' FontSize='16' FontWeight='SemiBold' Margin='0,0,0,10'/>
                  <StackPanel Orientation='Horizontal'>
                    <ToggleButton x:Name='btnDark' Content='🌙  Sötét mód' Margin='0,4,8,4'/>
                    <ToggleButton x:Name='btnLight' Content='☀  Világos mód'/>
                  </StackPanel>
                  <TextBlock Text='Kiemelő szín' Foreground='{DynamicResource SubText}' Margin='0,14,0,8'/>
                  <StackPanel Orientation='Horizontal'>
                    <Border x:Name='acc0' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                    <Border x:Name='acc1' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                    <Border x:Name='acc2' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                    <Border x:Name='acc3' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                    <Border x:Name='acc4' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                    <Border x:Name='acc5' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                  </StackPanel>
                </StackPanel>
              </Border>

              <Border x:Name='pnlFolders' Background='{DynamicResource Sub}' CornerRadius='20' Padding='20' Margin='0,0,0,12'>
                <StackPanel>
                  <TextBlock Text='Zenemappák' FontSize='16' FontWeight='SemiBold' Margin='0,0,0,4'/>
                  <TextBlock Text='A könyvtár ezekből a mappákból (és az almappáikból) épül, és azonnal frissül, ha változik bennük valami.' Foreground='{DynamicResource SubText}' FontSize='12' TextWrapping='Wrap' Margin='0,0,0,10'/>
                  <StackPanel x:Name='spFolders'/>
                  <Button x:Name='btnAddFolder' Content='➕  Mappa hozzáadása' Style='{StaticResource AccentBtn}' HorizontalAlignment='Left' Margin='0,8,0,0'/>
                </StackPanel>
              </Border>

              <Border Background='{DynamicResource Sub}' CornerRadius='20' Padding='20' Margin='0,0,0,12'>
                <StackPanel>
                  <TextBlock x:Name='tbPlayTitle' Text='Lejátszás és letöltés' FontSize='16' FontWeight='SemiBold' Margin='0,0,0,10'/>
                  <TextBlock Text='Indításkor folytassa ott, ahol abbahagytam' Foreground='{DynamicResource SubText}' Margin='0,0,0,4'/>
                  <StackPanel Orientation='Horizontal'>
                    <ToggleButton x:Name='btnResume' Content='Bekapcsolva' Margin='0,4,8,4'/>
                  </StackPanel>
                  <StackPanel x:Name='pnlFormat'>
                    <TextBlock Text='Letöltési formátum' Foreground='{DynamicResource SubText}' Margin='0,12,0,4'/>
                    <StackPanel Orientation='Horizontal'>
                      <ToggleButton x:Name='btnFmtAudio' Content='🎵  Csak hang (m4a, kicsi)' Margin='0,4,8,4'/>
                      <ToggleButton x:Name='btnFmtCompat' Content='🎞  Kompatibilis (mp4, nagyobb)'/>
                    </StackPanel>
                    <TextBlock Text='Ha egy szám nem játszható le, próbáld a Kompatibilis formátumot.' Foreground='{DynamicResource SubText}' FontSize='12' Margin='0,2,0,0'/>
                  </StackPanel>
                </StackPanel>
              </Border>

              <Border Background='{DynamicResource Sub}' CornerRadius='20' Padding='20' Margin='0,0,0,12'>
                <StackPanel>
                  <TextBlock Text='Rendszer' FontSize='16' FontWeight='SemiBold' Margin='0,0,0,10'/>
                  <TextBlock Text='Induljon el a program a Windows indulásakor' Foreground='{DynamicResource SubText}' Margin='0,0,0,4'/>
                  <StackPanel Orientation='Horizontal'>
                    <ToggleButton x:Name='btnStartup' Content='Kikapcsolva' Margin='0,4,8,4'/>
                  </StackPanel>
                  <TextBlock Text='Rendszerindításkor kicsinyítve (a tálcára) induljon' Foreground='{DynamicResource SubText}' Margin='0,12,0,4'/>
                  <StackPanel Orientation='Horizontal'>
                    <ToggleButton x:Name='btnStartMin' Content='Bekapcsolva' Margin='0,4,8,4'/>
                  </StackPanel>
                </StackPanel>
              </Border>

              <Border Background='{DynamicResource Sub}' CornerRadius='20' Padding='20' Margin='0,0,0,12'>
                <StackPanel>
                  <TextBlock Text='Tárhelyhasználat' FontSize='16' FontWeight='SemiBold' Margin='0,0,0,10'/>
                  <StackPanel x:Name='spStore'/>
                </StackPanel>
              </Border>

              <Border Background='{DynamicResource Sub}' CornerRadius='20' Padding='20'>
                <StackPanel>
                  <TextBlock Text='Karbantartás' FontSize='16' FontWeight='SemiBold' Margin='0,0,0,8'/>
                  <TextBlock x:Name='tbModeInfo' FontWeight='SemiBold' Margin='0,0,0,4'/>
                  <TextBlock x:Name='tbPaths' TextWrapping='Wrap' Foreground='{DynamicResource SubText}' FontSize='12' Margin='0,0,0,8'/>
                  <WrapPanel>
                    <Button x:Name='btnRedo' Content='🔄  Beállítás újrakezdése' Style='{StaticResource AccentBtn}' Margin='0,4,8,4'/>
                    <Button x:Name='btnClearCache' Content='🧹  Gyorsítótár törlése'/>
                    <Button x:Name='btnUpdYt' Content='⟳  yt-dlp frissítése'/>
                    <Button x:Name='btnOpenFolder2' Content='📁  Zenék mappája'/>
                    <Button x:Name='btnOpenData' Content='🗂  Adatmappa'/>
                  </WrapPanel>
                </StackPanel>
              </Border>
            </StackPanel>
          </ScrollViewer>
        </Border>
      </Grid>
    </Grid>

    <Border Grid.Row='1' Style='{StaticResource GlassCard}' Margin='14,7,14,14' Padding='20,12'>
      <Grid>
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width='*'/>
          <ColumnDefinition Width='2*'/>
          <ColumnDefinition Width='Auto'/>
        </Grid.ColumnDefinitions>
        <Grid VerticalAlignment='Center' Margin='0,0,12,0'>
          <Grid.ColumnDefinitions>
            <ColumnDefinition Width='Auto'/>
            <ColumnDefinition Width='*'/>
          </Grid.ColumnDefinitions>
          <Grid Width='72' Height='72'>
            <Border CornerRadius='18' Background='{DynamicResource Sel}'>
              <TextBlock Text='♪' FontSize='30' Foreground='{DynamicResource Accent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <Border x:Name='bdCover' CornerRadius='18'/>
          </Grid>
          <StackPanel Grid.Column='1' Margin='14,0,0,0' VerticalAlignment='Center'>
            <TextBlock x:Name='tbNow' Text='Nincs lejátszás' FontWeight='SemiBold' FontSize='15' TextTrimming='CharacterEllipsis'/>
            <TextBlock x:Name='tbNowArtist' Text='' Foreground='{DynamicResource SubText}' TextTrimming='CharacterEllipsis' Margin='0,2,0,0'/>
            <TextBlock x:Name='tbStatus' Text='Kész.' FontSize='11' Foreground='{DynamicResource Accent}' TextTrimming='CharacterEllipsis' Margin='0,5,0,0'/>
          </StackPanel>
        </Grid>
        <StackPanel Grid.Column='1' VerticalAlignment='Center'>
          <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' Margin='0,0,0,4'>
            <ToggleButton x:Name='btnShuffle' Style='{StaticResource CtrlToggle}' Content='&#xE8B1;' ToolTip='Véletlen sorrend'/>
            <Button x:Name='btnPrev' Style='{StaticResource CtrlBtn}' Content='&#xE892;' ToolTip='Előző'/>
            <Button x:Name='btnPlay' Style='{StaticResource PlayBtn}' Content='&#xE768;'/>
            <Button x:Name='btnNext' Style='{StaticResource CtrlBtn}' Content='&#xE893;' ToolTip='Következő'/>
            <Button x:Name='btnRepeat' Style='{StaticResource CtrlBtn}' Content='&#xE8EE;' ToolTip='Ismétlés'/>
          </StackPanel>
          <Grid>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width='Auto'/>
              <ColumnDefinition Width='*'/>
              <ColumnDefinition Width='Auto'/>
            </Grid.ColumnDefinitions>
            <TextBlock x:Name='tbPos' Text='0:00' VerticalAlignment='Center' FontSize='12' Foreground='{DynamicResource SubText}' MinWidth='34'/>
            <Slider x:Name='sdSeek' Grid.Column='1' Minimum='0' Maximum='1' Margin='10,0' IsMoveToPointEnabled='True' VerticalAlignment='Center'/>
            <TextBlock x:Name='tbDur' Grid.Column='2' Text='0:00' VerticalAlignment='Center' FontSize='12' Foreground='{DynamicResource SubText}' MinWidth='34' TextAlignment='Right'/>
          </Grid>
        </StackPanel>
        <StackPanel Grid.Column='2' Orientation='Horizontal' HorizontalAlignment='Right' VerticalAlignment='Center'>
          <Button x:Name='btnNowFav' Style='{StaticResource IconBtn}' Content='&#xEB51;' ToolTip='Kedvenc'/>
          <Button x:Name='btnSleep' Content='😴 ki' Padding='10,6' Margin='4,0' FontSize='12' ToolTip='Alvásidőzítő'/>
          <Button x:Name='btnMute' Style='{StaticResource IconBtn}' Content='&#xE767;' ToolTip='Némítás'/>
          <Slider x:Name='sdVol' Width='90' Minimum='0' Maximum='1' Value='0.8' Margin='4,0,0,0' VerticalAlignment='Center'/>
          <TextBlock x:Name='tbVol' Text='80%' Width='42' TextAlignment='Right' VerticalAlignment='Center' FontSize='12' Foreground='{DynamicResource SubText}' Margin='6,0,0,0'/>
        </StackPanel>
      </Grid>
    </Border>
    </Grid>

    <Grid x:Name='ovl' Background='#B0000000' Visibility='Collapsed' Panel.ZIndex='50'>
      <Border Style='{StaticResource GlassCard}' Background='{DynamicResource OvlCard}' Width='420'
              VerticalAlignment='Center' HorizontalAlignment='Center' Padding='24'>
        <StackPanel>
          <TextBlock x:Name='tbOvlTitle' FontSize='19' FontWeight='SemiBold'/>
          <ListBox x:Name='lbPick' MaxHeight='250' Margin='0,12,0,0' ItemTemplate='{StaticResource TplPl}'/>
          <TextBox x:Name='tbOvlInput' Height='44' Margin='0,14,0,0' VerticalContentAlignment='Center' Tag='Új lista neve...'/>
          <StackPanel Orientation='Horizontal' HorizontalAlignment='Right' Margin='0,16,0,0'>
            <Button x:Name='btnOvlCancel' Content='Mégse'/>
            <Button x:Name='btnOvlOk' Content='OK' Style='{StaticResource AccentBtn}'/>
          </StackPanel>
        </StackPanel>
      </Border>
    </Grid>

    <Grid x:Name='ovSetup' Visibility='Collapsed' Panel.ZIndex='100'>
      <Border Style='{StaticResource GlassCard}' Background='{DynamicResource OvlCard}' Width='680' MaxHeight='640'
              VerticalAlignment='Center' HorizontalAlignment='Center' Padding='36,30'>
        <DockPanel>
          <StackPanel DockPanel.Dock='Bottom' Margin='0,22,0,0'>
            <StackPanel x:Name='spDots' Orientation='Horizontal' HorizontalAlignment='Center' Margin='0,0,0,16'/>
            <Grid>
              <Button x:Name='btnSetCancel' Content='Mégse' HorizontalAlignment='Left' Margin='0'/>
              <StackPanel Orientation='Horizontal' HorizontalAlignment='Right'>
                <Button x:Name='btnSetBack' Content='←  Vissza'/>
                <Button x:Name='btnSetNext' Content='Tovább  →' Style='{StaticResource AccentBtn}'/>
              </StackPanel>
            </Grid>
          </StackPanel>
          <ScrollViewer VerticalScrollBarVisibility='Auto'>
            <Grid>
              <StackPanel x:Name='st0' HorizontalAlignment='Center' Margin='0,14'>
                <Border Width='88' Height='88' CornerRadius='30' Background='{DynamicResource AccentGrad}' HorizontalAlignment='Center'>
                  <TextBlock Text='♪' FontSize='48' FontWeight='Bold' Foreground='{DynamicResource OnAccent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                </Border>
                <TextBlock Text='Youtube Music Downloader Player' FontSize='27' FontWeight='SemiBold' TextAlignment='Center' TextWrapping='Wrap' Margin='0,24,0,8'/>
                <TextBlock Text='Néhány gyors kérdés, és használatra kész. Mindent bármikor megváltoztathatsz a Beállításokban.' Foreground='{DynamicResource SubText}' FontSize='14' TextAlignment='Center' TextWrapping='Wrap' Width='460'/>
              </StackPanel>

              <StackPanel x:Name='st1' Visibility='Collapsed'>
                <TextBlock Text='Hogyan szeretnéd használni?' FontSize='24' FontWeight='SemiBold'/>
                <TextBlock Text='Válaszd ki a módot. A Beállításokban később átválthatsz.' Foreground='{DynamicResource SubText}' Margin='0,4,0,18'/>
                <ToggleButton x:Name='mdPlayer' Style='{StaticResource ChoiceBtn}'>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width='64'/>
                      <ColumnDefinition Width='*'/>
                    </Grid.ColumnDefinitions>
                    <TextBlock Text='🎧' FontSize='34' VerticalAlignment='Center'/>
                    <StackPanel Grid.Column='1' VerticalAlignment='Center'>
                      <TextBlock Text='Zenelejátszó' FontSize='17' FontWeight='SemiBold'/>
                      <TextBlock Text='A gépeden lévő zenéket játssza le. Kiválasztasz egy vagy több mappát. Nincs internet, nincs letöltés.' TextWrapping='Wrap' Foreground='{DynamicResource SubText}' Margin='0,3,0,0'/>
                    </StackPanel>
                  </Grid>
                </ToggleButton>
                <ToggleButton x:Name='mdDl' Style='{StaticResource ChoiceBtn}'>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width='64'/>
                      <ColumnDefinition Width='*'/>
                    </Grid.ColumnDefinitions>
                    <TextBlock Text='⬇' FontSize='34' VerticalAlignment='Center'/>
                    <StackPanel Grid.Column='1' VerticalAlignment='Center'>
                      <TextBlock Text='Letöltő és lejátszó' FontSize='17' FontWeight='SemiBold'/>
                      <TextBlock Text='Keress rá bármire a YouTube Musicon, hallgasd meg az első 20 mp-et, majd töltsd le a program mappájába.' TextWrapping='Wrap' Foreground='{DynamicResource SubText}' Margin='0,3,0,0'/>
                    </StackPanel>
                  </Grid>
                </ToggleButton>
                <TextBlock x:Name='tbSetModeWarn' Foreground='#FF6B81' Margin='4,0,0,0'/>
              </StackPanel>

              <StackPanel x:Name='st2' Visibility='Collapsed'>
                <TextBlock Text='Hol vannak a zenéid?' FontSize='24' FontWeight='SemiBold'/>
                <TextBlock Text='Adj hozzá egy vagy több mappát. Az almappákat is beolvassa, és figyeli a változásokat.' Foreground='{DynamicResource SubText}' TextWrapping='Wrap' Margin='0,4,0,18'/>
                <StackPanel x:Name='spSetFolders'/>
                <Button x:Name='btnSetAddFolder' Content='➕  Mappa hozzáadása' Style='{StaticResource AccentBtn}' HorizontalAlignment='Left' Margin='0,10,0,0'/>
                <TextBlock x:Name='tbSetFolderWarn' Foreground='#FF6B81' Margin='4,4,0,0'/>
              </StackPanel>

              <StackPanel x:Name='st3' Visibility='Collapsed'>
                <TextBlock Text='Letöltési formátum' FontSize='24' FontWeight='SemiBold'/>
                <TextBlock Text='Ezt később a Beállításokban is átállíthatod.' Foreground='{DynamicResource SubText}' Margin='0,4,0,18'/>
                <ToggleButton x:Name='sBtnAudio' Style='{StaticResource ChoiceBtn}'>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width='64'/>
                      <ColumnDefinition Width='*'/>
                    </Grid.ColumnDefinitions>
                    <TextBlock Text='🎵' FontSize='34' VerticalAlignment='Center'/>
                    <StackPanel Grid.Column='1' VerticalAlignment='Center'>
                      <TextBlock Text='Csak hang (m4a)' FontSize='17' FontWeight='SemiBold'/>
                      <TextBlock Text='Kicsi fájlok, jó hangminőség. Ajánlott.' TextWrapping='Wrap' Foreground='{DynamicResource SubText}' Margin='0,3,0,0'/>
                    </StackPanel>
                  </Grid>
                </ToggleButton>
                <ToggleButton x:Name='sBtnCompat' Style='{StaticResource ChoiceBtn}'>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width='64'/>
                      <ColumnDefinition Width='*'/>
                    </Grid.ColumnDefinitions>
                    <TextBlock Text='🎞' FontSize='34' VerticalAlignment='Center'/>
                    <StackPanel Grid.Column='1' VerticalAlignment='Center'>
                      <TextBlock Text='Kompatibilis (mp4)' FontSize='17' FontWeight='SemiBold'/>
                      <TextBlock Text='Nagyobb fájlok, de szinte biztosan lejátszható. Akkor válaszd, ha az m4a nem szól.' TextWrapping='Wrap' Foreground='{DynamicResource SubText}' Margin='0,3,0,0'/>
                    </StackPanel>
                  </Grid>
                </ToggleButton>
              </StackPanel>

              <StackPanel x:Name='st4' Visibility='Collapsed'>
                <TextBlock Text='Megjelenés' FontSize='24' FontWeight='SemiBold'/>
                <TextBlock Text='A változás azonnal látszik.' Foreground='{DynamicResource SubText}' Margin='0,4,0,16'/>
                <StackPanel Orientation='Horizontal'>
                  <ToggleButton x:Name='sBtnDark' Content='🌙  Sötét mód' Margin='0,4,8,4'/>
                  <ToggleButton x:Name='sBtnLight' Content='☀  Világos mód'/>
                </StackPanel>
                <TextBlock Text='Kiemelő szín' Foreground='{DynamicResource SubText}' Margin='0,14,0,8'/>
                <StackPanel Orientation='Horizontal'>
                  <Border x:Name='sacc0' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                  <Border x:Name='sacc1' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                  <Border x:Name='sacc2' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                  <Border x:Name='sacc3' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                  <Border x:Name='sacc4' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                  <Border x:Name='sacc5' Width='34' Height='34' CornerRadius='17' Margin='0,0,12,0' Cursor='Hand'/>
                </StackPanel>
                <Border Background='{DynamicResource Sub}' CornerRadius='20' Padding='16' Margin='0,20,0,0'>
                  <Grid>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width='Auto'/>
                      <ColumnDefinition Width='*'/>
                      <ColumnDefinition Width='Auto'/>
                    </Grid.ColumnDefinitions>
                    <Border Width='56' Height='56' CornerRadius='14' Background='{DynamicResource Sel}'>
                      <TextBlock Text='♪' FontSize='24' Foreground='{DynamicResource Accent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                    <StackPanel Grid.Column='1' Margin='14,0' VerticalAlignment='Center'>
                      <TextBlock Text='Példa szám' FontWeight='SemiBold' FontSize='14'/>
                      <TextBlock Text='Példa előadó' Foreground='{DynamicResource SubText}' FontSize='12'/>
                      <Slider Minimum='0' Maximum='1' Value='0.4' IsHitTestVisible='False' Margin='0,6,0,0'/>
                    </StackPanel>
                    <Border Grid.Column='2' Width='48' Height='48' CornerRadius='24' Background='{DynamicResource AccentGrad}'>
                      <TextBlock Text='&#xE768;' FontFamily='Segoe MDL2 Assets' FontSize='18' Foreground='{DynamicResource OnAccent}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
                    </Border>
                  </Grid>
                </Border>
              </StackPanel>

              <StackPanel x:Name='st5' Visibility='Collapsed' HorizontalAlignment='Center' Margin='0,14'>
                <TextBlock Text='🎉' FontSize='60' HorizontalAlignment='Center'/>
                <TextBlock Text='Minden kész!' FontSize='27' FontWeight='SemiBold' HorizontalAlignment='Center' Margin='0,10,0,8'/>
                <TextBlock x:Name='tbSetSummary' Foreground='{DynamicResource SubText}' FontSize='14' TextAlignment='Center' TextWrapping='Wrap' Width='460'/>
              </StackPanel>
            </Grid>
          </ScrollViewer>
        </DockPanel>
      </Border>
    </Grid>
  </Grid>
</Window>";

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    [DllImport("dwmapi.dll")]
    static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    struct MARGINS { public int l, r, t, b; }

    static readonly string[] Exts = { ".m4a", ".mp3", ".mp4", ".wav", ".wma", ".aac", ".flac", ".ogg" };
    static readonly string[] TempExts = { ".part", ".ytdl", ".tmp", ".temp", ".jpg", ".jpeg", ".png", ".webp" };
    static readonly string[] AccDark = { "#8AB4FF", "#FF7AB6", "#5FE3A1", "#FFB65C", "#B58CFF", "#4FD8E8" };
    static readonly string[] AccLight = { "#3D6BFF", "#E0408F", "#13A36B", "#E5820B", "#8A4DFF", "#0FA3B8" };
    static readonly string[] SortNames = { "Név", "Előadó", "Legújabb", "Méret" };
    static readonly int[] SleepOpts = { 0, 15, 30, 60, 90 };
    const string FavName = "Kedvencek";
    const string NoPlay = "Nincs lejátszás";
    const string AppTitle = "Youtube Music Downloader Player";
    // A csúszka 100%-ához tartozó legnagyobb tényleges hangerő (0..1). Ha még mindig hangos, csökkentsd (pl. 0.5).
    const double MaxGain = 0.7;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "YoutubeMusicDownloaderPlayer";

    Window win;
    IntPtr hwnd;
    string baseDir, musicDir, dataDir, cacheDir, thumbDir, ytdlp, exePath;
    string settingsFile, listsFile, metaFile, sessionFile, histFile, durFile;
    MediaPlayer mp = new MediaPlayer();
    DispatcherTimer timer, fsTimer;
    Random rnd = new Random();

    TextBox tbQuery, tbFilter, tbOvlInput;
    ListBox lbResults, lbLib, lbLists, lbListTracks, lbQueue, lbPick;
    Button btnPlay, btnRepeat, btnSort, btnSleep, btnMute, btnNowFav, btnOvlOk;
    Button btnClearCache, btnUpdYt, btnOpenFolder2;
    Button btnSetBack, btnSetNext, btnSetCancel, btnSetAddFolder;
    ToggleButton btnShuffle, btnDark, btnLight, btnFmtAudio, btnFmtCompat, btnResume;
    ToggleButton btnStartup, btnStartMin;
    ToggleButton mdPlayer, mdDl, sBtnAudio, sBtnCompat, sBtnDark, sBtnLight;
    ToggleButton[] nav = new ToggleButton[5];
    Border[] acc = new Border[6];
    Border[] sacc = new Border[6];
    Border[] pg = new Border[5];
    StackPanel[] st = new StackPanel[6];
    Slider sdSeek, sdVol;
    TextBlock tbNow, tbNowArtist, tbStatus, tbPos, tbDur, tbPaths, tbLibStats, tbLibEmpty, tbVol;
    TextBlock tbListName, tbListStats, tbListEmpty, tbQueueStats, tbQueueEmpty, tbSelInfo;
    TextBlock tbSideStore, tbSideCount, tbSideDl, tbOvlTitle, tbSideTitle, tbSub;
    TextBlock tbSetModeWarn, tbSetFolderWarn, tbSetSummary, tbPlayTitle, tbModeInfo;
    Border bdCover, pnlFolders;
    Grid ovl, ovSetup, mainGrid;
    StackPanel spEmpty, spHistory, spStore, spDots, spSetFolders, spFolders, pnlFormat;
    WrapPanel wpHist;

    // tálca-előnézet gombok
    ThumbButtonInfo thumbPrev, thumbPlay, thumbNext;
    ImageSource imgPrev, imgNext, imgPlay, imgPause;

    // smooth scroll
    Dictionary<ScrollViewer, ScrollState> scr = new Dictionary<ScrollViewer, ScrollState>();
    bool scrollHooked;
    TimeSpan lastRender = TimeSpan.Zero;

    List<string> play = new List<string>();
    List<string> orig = new List<string>();
    int pos = -1;
    bool shuffle, previewMode, isPlaying, updating, seeking, dark = true, glass, compat, resume = true, muted, metaFilled;
    bool playerMode, setupDone, setupRedo, modeChosen;
    bool startMin = true, startupOn, launchedAtStartup, resumePlay;
    WindowState lastState = WindowState.Normal;
    int repeat = 0, accent = 0, sortMode = 0, page = 0, searchGen = 0, previewGen = 0, sleepIdx = 0, saveTick = 0, ovlMode = 0;
    double vol = 0.8, resumeSeek = 0;
    DateTime sleepAt = DateTime.MinValue;
    string curFile, lastErr = "";
    string winSetting = "";
    List<PlayList> lists = new List<PlayList>();
    PlayList activePl, favList;
    Dictionary<string, string[]> meta = new Dictionary<string, string[]>();
    Dictionary<string, double> durs = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
    Process enrichProc;
    List<Process> running = new List<Process>();
    Queue<Song> dlQueue = new Queue<Song>();
    Song dlCurrent;
    bool dlBusy;
    Dictionary<string, PlayList> addAfter = new Dictionary<string, PlayList>();
    HashSet<string> thumbTried = new HashSet<string>();
    List<string> history = new List<string>();
    Action<PlayList> pickCb;
    Action<string> textCb;

    List<string> folders = new List<string>();
    List<string> libPaths = new List<string>();
    List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
    int setupIdx;
    List<int> setupSteps = new List<int>();
    bool sDark, sCompat, sPlayer;
    int sAccent;
    List<string> sFolders = new List<string>();

    T G<T>(string name) { return (T)win.FindName(name); }
    void UI(Action a) { win.Dispatcher.BeginInvoke(a); }
    void SetStatus(string s) { tbStatus.Text = s; }

    static bool SameP(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static bool InPl(PlayList pl, string p) { return pl != null && pl.Files.Any(f => SameP(f, p)); }
    static void RemFrom(PlayList pl, string p) { if (pl != null) pl.Files.RemoveAll(f => SameP(f, p)); }
    string FullP(string x)
    {
        try { return Path.IsPathRooted(x) ? x : Path.Combine(musicDir, x); } catch { return x; }
    }

    static DependencyObject ParentOf(DependencyObject d)
    {
        if (d == null) return null;
        if (d is Visual) return VisualTreeHelper.GetParent(d);
        FrameworkContentElement fce = d as FrameworkContentElement;
        if (fce != null) return fce.Parent;
        return null;
    }

    static bool OnButton(object src)
    {
        DependencyObject d = src as DependencyObject;
        while (d != null)
        {
            if (d is ButtonBase) return true;
            if (d is ListBoxItem) return false;
            d = ParentOf(d);
        }
        return false;
    }

    static int ClickedIndex(ListBox lb, object src)
    {
        if (OnButton(src)) return -1;
        DependencyObject d = src as DependencyObject;
        ListBoxItem it = null;
        while (d != null)
        {
            it = d as ListBoxItem;
            if (it != null) break;
            d = ParentOf(d);
        }
        if (it == null) return -1;
        return lb.ItemContainerGenerator.IndexFromContainer(it);
    }

    public Window Build()
    {
        baseDir = AppDomain.CurrentDomain.BaseDirectory;
        musicDir = Path.Combine(baseDir, "musics");
        dataDir = Path.Combine(baseDir, "data");
        cacheDir = Path.Combine(dataDir, "cache");
        thumbDir = Path.Combine(dataDir, "thumbs");
        ytdlp = Path.Combine(dataDir, "yt-dlp.exe");
        settingsFile = Path.Combine(dataDir, "settings.txt");
        listsFile = Path.Combine(dataDir, "playlists.txt");
        metaFile = Path.Combine(dataDir, "meta.txt");
        sessionFile = Path.Combine(dataDir, "session.txt");
        histFile = Path.Combine(dataDir, "history.txt");
        durFile = Path.Combine(dataDir, "durs.txt");
        try { exePath = System.Reflection.Assembly.GetExecutingAssembly().Location; } catch { exePath = ""; }
        try { Directory.CreateDirectory(dataDir); } catch { }

        launchedAtStartup = Environment.GetCommandLineArgs().Skip(1)
            .Any(a => string.Equals(a, "--startup", StringComparison.OrdinalIgnoreCase));

        win = (Window)XamlReader.Parse(Xaml);

        tbQuery = G<TextBox>("tbQuery"); tbFilter = G<TextBox>("tbFilter"); tbOvlInput = G<TextBox>("tbOvlInput");
        lbResults = G<ListBox>("lbResults"); lbLib = G<ListBox>("lbLib");
        lbLists = G<ListBox>("lbLists"); lbListTracks = G<ListBox>("lbListTracks");
        lbQueue = G<ListBox>("lbQueue"); lbPick = G<ListBox>("lbPick");
        btnPlay = G<Button>("btnPlay"); btnRepeat = G<Button>("btnRepeat");
        btnSort = G<Button>("btnSort"); btnSleep = G<Button>("btnSleep");
        btnMute = G<Button>("btnMute"); btnNowFav = G<Button>("btnNowFav");
        btnOvlOk = G<Button>("btnOvlOk");
        btnClearCache = G<Button>("btnClearCache"); btnUpdYt = G<Button>("btnUpdYt"); btnOpenFolder2 = G<Button>("btnOpenFolder2");
        btnSetBack = G<Button>("btnSetBack"); btnSetNext = G<Button>("btnSetNext");
        btnSetCancel = G<Button>("btnSetCancel"); btnSetAddFolder = G<Button>("btnSetAddFolder");
        btnShuffle = G<ToggleButton>("btnShuffle");
        btnDark = G<ToggleButton>("btnDark"); btnLight = G<ToggleButton>("btnLight");
        btnFmtAudio = G<ToggleButton>("btnFmtAudio"); btnFmtCompat = G<ToggleButton>("btnFmtCompat");
        btnResume = G<ToggleButton>("btnResume");
        btnStartup = G<ToggleButton>("btnStartup"); btnStartMin = G<ToggleButton>("btnStartMin");
        mdPlayer = G<ToggleButton>("mdPlayer"); mdDl = G<ToggleButton>("mdDl");
        sBtnAudio = G<ToggleButton>("sBtnAudio"); sBtnCompat = G<ToggleButton>("sBtnCompat");
        sBtnDark = G<ToggleButton>("sBtnDark"); sBtnLight = G<ToggleButton>("sBtnLight");
        nav[0] = G<ToggleButton>("navSearch"); nav[1] = G<ToggleButton>("navLib");
        nav[2] = G<ToggleButton>("navLists"); nav[3] = G<ToggleButton>("navQueue"); nav[4] = G<ToggleButton>("navSet");
        for (int i = 0; i < 6; i++) { acc[i] = G<Border>("acc" + i); sacc[i] = G<Border>("sacc" + i); st[i] = G<StackPanel>("st" + i); }
        pg[0] = G<Border>("pgSearch"); pg[1] = G<Border>("pgLib"); pg[2] = G<Border>("pgLists");
        pg[3] = G<Border>("pgQueue"); pg[4] = G<Border>("pgSet");
        sdSeek = G<Slider>("sdSeek"); sdVol = G<Slider>("sdVol");
        tbNow = G<TextBlock>("tbNow"); tbNowArtist = G<TextBlock>("tbNowArtist");
        tbStatus = G<TextBlock>("tbStatus"); tbPos = G<TextBlock>("tbPos"); tbDur = G<TextBlock>("tbDur");
        tbVol = G<TextBlock>("tbVol");
        tbPaths = G<TextBlock>("tbPaths"); tbLibStats = G<TextBlock>("tbLibStats"); tbLibEmpty = G<TextBlock>("tbLibEmpty");
        tbListName = G<TextBlock>("tbListName"); tbListStats = G<TextBlock>("tbListStats"); tbListEmpty = G<TextBlock>("tbListEmpty");
        tbQueueStats = G<TextBlock>("tbQueueStats"); tbQueueEmpty = G<TextBlock>("tbQueueEmpty");
        tbSelInfo = G<TextBlock>("tbSelInfo");
        tbSideStore = G<TextBlock>("tbSideStore"); tbSideCount = G<TextBlock>("tbSideCount"); tbSideDl = G<TextBlock>("tbSideDl");
        tbSideTitle = G<TextBlock>("tbSideTitle"); tbSub = G<TextBlock>("tbSub");
        tbOvlTitle = G<TextBlock>("tbOvlTitle");
        tbSetModeWarn = G<TextBlock>("tbSetModeWarn"); tbSetFolderWarn = G<TextBlock>("tbSetFolderWarn");
        tbSetSummary = G<TextBlock>("tbSetSummary"); tbPlayTitle = G<TextBlock>("tbPlayTitle"); tbModeInfo = G<TextBlock>("tbModeInfo");
        bdCover = G<Border>("bdCover"); pnlFolders = G<Border>("pnlFolders");
        ovl = G<Grid>("ovl"); ovSetup = G<Grid>("ovSetup"); mainGrid = G<Grid>("mainGrid");
        spEmpty = G<StackPanel>("spEmpty"); spHistory = G<StackPanel>("spHistory"); spStore = G<StackPanel>("spStore");
        spDots = G<StackPanel>("spDots"); spSetFolders = G<StackPanel>("spSetFolders");
        spFolders = G<StackPanel>("spFolders"); pnlFormat = G<StackPanel>("pnlFormat");
        wpHist = G<WrapPanel>("wpHist");

        lbResults.ItemTemplate = (DataTemplate)win.FindResource("TplSearch");
        lbLib.ItemTemplate = (DataTemplate)win.FindResource("TplLib");

        SetIcon();
        SetupThumbs();

        LoadSettings();
        LoadLists();
        LoadMeta();
        LoadHistory();
        LoadDurs();
        startupOn = IsStartupOn();
        if (startupOn) SetStartup(true); // az elérési út frissítése, ha az exe-t áthelyezték
        sdVol.Value = vol;
        ApplyVolume();
        btnShuffle.IsChecked = shuffle;
        ApplyTheme();
        UpdateRepeatButton();
        UpdateSleepButton();
        btnSort.Content = "⇅  " + SortNames[sortMode];
        ApplyWindowBounds();
        win.StateChanged += (s, e) => { if (win.WindowState != WindowState.Minimized) lastState = win.WindowState; };
        if (launchedAtStartup && startMin && setupDone) win.WindowState = WindowState.Minimized;

        win.PreviewMouseWheel += OnWheel;

        fsTimer = new DispatcherTimer();
        fsTimer.Interval = TimeSpan.FromMilliseconds(700);
        fsTimer.Tick += (s, e) =>
        {
            fsTimer.Stop();
            RefreshLibrary(true);
            if (page == 2) RefreshListTracks();
            UpdateStorage();
        };

        win.SourceInitialized += (s, e) =>
        {
            TryGlass();
            ApplyTheme();
            try
            {
                HwndSource src = HwndSource.FromHwnd(hwnd);
                src.AddHook(new HwndSourceHook(WndProc));
                RegisterHotKey(hwnd, 9001, 0, 0xB3);
                RegisterHotKey(hwnd, 9002, 0, 0xB0);
                RegisterHotKey(hwnd, 9003, 0, 0xB1);
            }
            catch { }
        };
        win.Closing += (s, e) =>
        {
            if (ovSetup.Visibility == Visibility.Visible && setupRedo) RestoreSnap();
            SaveSettings(); SaveLists(); SaveMeta(); SaveSession(); SaveDurs();
            try { UnregisterHotKey(hwnd, 9001); UnregisterHotKey(hwnd, 9002); UnregisterHotKey(hwnd, 9003); } catch { }
            foreach (FileSystemWatcher w in watchers) { try { w.Dispose(); } catch { } }
            KillAll();
            mp.Close();
        };

        win.PreviewDragOver += (s, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; }
        };
        win.PreviewDrop += (s, e) => { ImportFiles(e.Data.GetData(DataFormats.FileDrop) as string[]); e.Handled = true; };

        win.PreviewKeyDown += (s, e) =>
        {
            if (ovSetup.Visibility == Visibility.Visible) return;
            if (ovl.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape) { HideOvl(); e.Handled = true; }
                return;
            }
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool typing = Keyboard.FocusedElement is TextBox;
            if (e.Key == Key.Space && !typing) { TogglePlay(); e.Handled = true; }
            else if (ctrl && e.Key == Key.Right) { Next(false); e.Handled = true; }
            else if (ctrl && e.Key == Key.Left) { Prev(); e.Handled = true; }
            else if (ctrl && e.Key == Key.Up) { sdVol.Value = Math.Min(1, sdVol.Value + 0.05); e.Handled = true; }
            else if (ctrl && e.Key == Key.Down) { sdVol.Value = Math.Max(0, sdVol.Value - 0.05); e.Handled = true; }
            else if (ctrl && e.Key == Key.F)
            {
                if (!playerMode) { ShowPage(0); tbQuery.Focus(); tbQuery.SelectAll(); }
                else { ShowPage(1); tbFilter.Focus(); tbFilter.SelectAll(); }
                e.Handled = true;
            }
        };

        for (int i = 0; i < 5; i++)
        {
            int idx = i;
            nav[i].Click += (s, e) => ShowPage(idx);
        }

        // --- setup képernyő ---
        mdPlayer.Click += (s, e) => { playerMode = true; modeChosen = true; tbSetModeWarn.Text = ""; UpdateToggles(); ShowDots(); };
        mdDl.Click += (s, e) => { playerMode = false; modeChosen = true; tbSetModeWarn.Text = ""; UpdateToggles(); ShowDots(); };
        sBtnAudio.Click += (s, e) => { compat = false; UpdateToggles(); };
        sBtnCompat.Click += (s, e) => { compat = true; UpdateToggles(); };
        sBtnDark.Click += (s, e) => { dark = true; ApplyTheme(); };
        sBtnLight.Click += (s, e) => { dark = false; ApplyTheme(); };
        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            sacc[i].MouseLeftButtonUp += (s, e) => { accent = idx; ApplyTheme(); };
        }
        btnSetAddFolder.Click += (s, e) => AddFolderDialog();
        btnSetBack.Click += (s, e) => { if (setupIdx > 0) { setupIdx--; ShowStep(); } };
        btnSetNext.Click += (s, e) => SetupNext();
        btnSetCancel.Click += (s, e) =>
        {
            RestoreSnap();
            ApplyTheme();
            ovSetup.Visibility = Visibility.Collapsed;
            mainGrid.Visibility = Visibility.Visible;
        };
        G<Button>("btnRedo").Click += (s, e) => ShowSetup(true);
        G<Button>("btnAddFolder").Click += (s, e) => AddFolderDialog();

        // --- keresés ---
        G<Button>("btnSearch").Click += (s, e) => DoSearch();
        tbQuery.KeyDown += (s, e) => { if (e.Key == Key.Enter) DoSearch(); };
        lbResults.MouseDoubleClick += (s, e) =>
        {
            int i = ClickedIndex(lbResults, e.OriginalSource);
            if (i >= 0 && i < lbResults.Items.Count) DoPreview(lbResults.Items[i] as Song);
        };
        lbResults.SelectionChanged += (s, e) =>
        {
            int n = lbResults.SelectedItems.Count;
            tbSelInfo.Text = n > 0 ? n + " kijelölve" : "";
        };
        HookRows(lbResults, (tag, o) =>
        {
            Song t = o as Song;
            if (t == null) return;
            if (tag == "prev") DoPreview(t);
            else if (tag == "dl") EnqueueDownload(t, null);
            else if (tag == "add") ShowPick("Letöltés és hozzáadás listához", pl => EnqueueDownload(t, pl));
        });
        G<Button>("btnDlSel").Click += (s, e) =>
        {
            List<Song> sel = lbResults.SelectedItems.Cast<Song>().ToList();
            if (sel.Count == 0) { SetStatus("Jelölj ki egy vagy több találatot."); return; }
            foreach (Song t in sel) EnqueueDownload(t, null);
        };
        G<Button>("btnAddSel").Click += (s, e) =>
        {
            List<Song> sel = lbResults.SelectedItems.Cast<Song>().ToList();
            if (sel.Count == 0) { SetStatus("Jelölj ki egy vagy több találatot."); return; }
            ShowPick("Letöltés és hozzáadás listához", pl => { foreach (Song t in sel) EnqueueDownload(t, pl); });
        };
        G<Button>("btnClearHist").Click += (s, e) => { history.Clear(); SaveHistory(); RefreshHistory(); };

        // --- könyvtár ---
        G<Button>("btnRefresh").Click += (s, e) => RefreshLibrary(true);
        G<Button>("btnOpenFolder").Click += (s, e) => OpenMusicFolder();
        btnOpenFolder2.Click += (s, e) => OpenMusicFolder();
        G<Button>("btnOpenData").Click += (s, e) => OpenPath(dataDir);
        tbFilter.TextChanged += (s, e) => RefreshLibrary(false);
        btnSort.Click += (s, e) =>
        {
            sortMode = (sortMode + 1) % SortNames.Length;
            btnSort.Content = "⇅  " + SortNames[sortMode];
            RefreshLibrary(false);
        };
        G<Button>("btnLibPlay").Click += (s, e) => LibPlay();
        lbLib.MouseDoubleClick += (s, e) =>
        {
            int i = ClickedIndex(lbLib, e.OriginalSource);
            if (i >= 0) PlayQueue(LibFiles(), i);
        };
        G<Button>("btnLibNext").Click += (s, e) => PlayNext(SelPaths(lbLib));
        G<Button>("btnLibQueue").Click += (s, e) => AddToQueue(SelPaths(lbLib));
        G<Button>("btnLibAdd").Click += (s, e) =>
        {
            List<string> sel = SelPaths(lbLib);
            if (sel.Count == 0) { SetStatus("Jelölj ki egy vagy több számot a könyvtárban."); return; }
            ShowPick("Hozzáadás listához", pl => AddFilesToList(pl, sel));
        };
        G<Button>("btnLibDel").Click += (s, e) => DeleteSelectedLib();
        HookRows(lbLib, (tag, o) =>
        {
            LibItem it = o as LibItem;
            if (it == null) return;
            if (tag == "fav") ToggleFav(it.Path);
            else if (tag == "add") ShowPick("Hozzáadás listához", pl => AddFilesToList(pl, new List<string> { it.Path }));
        });

        // --- listák ---
        G<Button>("btnNewList").Click += (s, e) =>
            ShowPrompt("Új lejátszási lista", "", "Létrehozás", name =>
            {
                PlayList pl = new PlayList(name);
                lists.Add(pl);
                activePl = pl;
                SaveLists(); RefreshLists();
            });
        G<Button>("btnDelList").Click += (s, e) => DeleteList();
        G<Button>("btnRenList").Click += (s, e) =>
        {
            if (activePl == null || activePl.Special) { SetStatus("A Kedvencek lista nem nevezhető át."); return; }
            ShowPrompt("Lista átnevezése", activePl.Name, "Mentés", name => { activePl.Name = name; SaveLists(); RefreshLists(); });
        };
        lbLists.SelectionChanged += (s, e) =>
        {
            PlayList pl = lbLists.SelectedItem as PlayList;
            if (pl != null && pl != activePl) { activePl = pl; RefreshListTracks(); }
        };
        G<Button>("btnPlayList").Click += (s, e) => PlayActiveList(0, false);
        G<Button>("btnShufList").Click += (s, e) => PlayActiveList(0, true);
        lbListTracks.MouseDoubleClick += (s, e) =>
        {
            int i = ClickedIndex(lbListTracks, e.OriginalSource);
            if (i >= 0) PlayActiveList(i, false);
        };
        HookRows(lbListTracks, (tag, o) =>
        {
            LibItem it = o as LibItem;
            if (it == null) return;
            if (tag == "fav") ToggleFav(it.Path);
            else if (tag == "rem")
            {
                if (activePl == null) return;
                RemFrom(activePl, it.Path);
                SaveLists(); RefreshLists();
                SyncFav();
            }
        });

        // --- sor ---
        lbQueue.MouseDoubleClick += (s, e) =>
        {
            int i = ClickedIndex(lbQueue, e.OriginalSource);
            if (i >= 0) PlayPos(i);
        };
        HookRows(lbQueue, (tag, o) =>
        {
            LibItem it = o as LibItem;
            if (it == null) return;
            if (tag == "fav") ToggleFav(it.Path);
            else if (tag == "rem") RemoveFromQueue(it.Path);
        });
        G<Button>("btnQClear").Click += (s, e) => ClearQueue();
        G<Button>("btnQSave").Click += (s, e) =>
        {
            if (play.Count == 0) { SetStatus("A sor üres."); return; }
            List<string> snap = new List<string>(play);
            ShowPrompt("Sor mentése listaként", "Sor – " + DateTime.Now.ToString("MM.dd. HH:mm"), "Mentés", name =>
            {
                PlayList pl = new PlayList(name);
                lists.Add(pl);
                AddFilesToList(pl, snap);
            });
        };

        // --- beállítások ---
        btnDark.Click += (s, e) => { dark = true; ApplyTheme(); SaveSettings(); };
        btnLight.Click += (s, e) => { dark = false; ApplyTheme(); SaveSettings(); };
        btnFmtAudio.Click += (s, e) => { compat = false; UpdateToggles(); SaveSettings(); };
        btnFmtCompat.Click += (s, e) => { compat = true; UpdateToggles(); SaveSettings(); };
        btnResume.Click += (s, e) => { resume = !resume; UpdateToggles(); SaveSettings(); };
        btnStartup.Click += (s, e) =>
        {
            bool want = !startupOn;
            if (SetStartup(want)) startupOn = want;
            UpdateToggles();
        };
        btnStartMin.Click += (s, e) => { startMin = !startMin; UpdateToggles(); SaveSettings(); };
        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            acc[i].MouseLeftButtonUp += (s, e) => { accent = idx; ApplyTheme(); SaveSettings(); };
        }
        btnUpdYt.Click += (s, e) => UpdateYtDlp();
        btnClearCache.Click += (s, e) =>
        {
            try { foreach (string f in Directory.GetFiles(cacheDir)) { try { File.Delete(f); } catch { } } } catch { }
            SetStatus("Gyorsítótár törölve.");
            UpdateStorage();
        };

        // --- lejátszó ---
        btnPlay.Click += (s, e) => TogglePlay();
        G<Button>("btnNext").Click += (s, e) => Next(false);
        G<Button>("btnPrev").Click += (s, e) => Prev();
        btnRepeat.Click += (s, e) => { repeat = (repeat + 1) % 3; UpdateRepeatButton(); };
        btnShuffle.Click += (s, e) => { shuffle = btnShuffle.IsChecked == true; ApplyShuffle(); };
        btnNowFav.Click += (s, e) => { if (curFile != null && !previewMode) ToggleFav(curFile); };
        btnMute.Click += (s, e) => { muted = !muted; ApplyVolume(); };
        btnSleep.Click += (s, e) =>
        {
            sleepIdx = (sleepIdx + 1) % SleepOpts.Length;
            sleepAt = SleepOpts[sleepIdx] == 0 ? DateTime.MinValue : DateTime.Now.AddMinutes(SleepOpts[sleepIdx]);
            UpdateSleepButton();
        };
        sdSeek.ValueChanged += (s, e) =>
        {
            if (updating) return;
            if (seeking) { tbPos.Text = Fmt(sdSeek.Value); return; }
            mp.Position = TimeSpan.FromSeconds(sdSeek.Value);
        };
        sdSeek.PreviewMouseLeftButtonDown += (s, e) => { seeking = true; };
        sdSeek.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) =>
        {
            if (seeking) { seeking = false; mp.Position = TimeSpan.FromSeconds(sdSeek.Value); }
        }), true);
        sdVol.ValueChanged += (s, e) =>
        {
            vol = sdVol.Value;
            if (vol > 0) muted = false;
            ApplyVolume();
        };
        sdVol.MouseWheel += (s, e) =>
        {
            double nv = sdVol.Value + (e.Delta > 0 ? 0.05 : -0.05);
            sdVol.Value = Math.Max(0, Math.Min(1, nv));
            e.Handled = true;
        };

        mp.MediaOpened += (s, e) =>
        {
            if (resumeSeek > 1) mp.Position = TimeSpan.FromSeconds(resumeSeek);
            resumeSeek = 0;
            try
            {
                if (!previewMode && curFile != null && mp.NaturalDuration.HasTimeSpan)
                    RecordDur(curFile, mp.NaturalDuration.TimeSpan.TotalSeconds);
            }
            catch { }
            if (resumePlay)
            {
                resumePlay = false;
                try { mp.Play(); isPlaying = true; UpdatePlayButton(); } catch { }
            }
        };
        mp.MediaEnded += (s, e) =>
        {
            if (previewMode) { isPlaying = false; UpdatePlayButton(); }
            else Next(true);
        };
        mp.MediaFailed += (s, e) =>
        {
            resumeSeek = 0;
            resumePlay = false;
            string m = (e.ErrorException != null) ? e.ErrorException.Message : "ismeretlen hiba";
            isPlaying = false;
            UpdatePlayButton();
            SetStatus("Nem játszható le (" + m + ")." + (playerMode ? "" : " Próbáld a Beállításokban a Kompatibilis formátumot."));
        };

        ovl.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == ovl) HideOvl(); };
        G<Button>("btnOvlCancel").Click += (s, e) => HideOvl();
        btnOvlOk.Click += (s, e) => OvlOk();
        tbOvlInput.KeyDown += (s, e) => { if (e.Key == Key.Enter) OvlOk(); };
        lbPick.SelectionChanged += (s, e) =>
        {
            PlayList pl = lbPick.SelectedItem as PlayList;
            if (pl == null || ovlMode != 1) return;
            Action<PlayList> cb = pickCb;
            HideOvl();
            lbPick.SelectedIndex = -1;
            if (cb != null) cb(pl);
        };

        timer = new DispatcherTimer();
        timer.Interval = TimeSpan.FromMilliseconds(250);
        timer.Tick += (s, e) => Tick();
        timer.Start();

        ApplyMode();
        RefreshHistory();
        UpdateRepeatButton();
        UpdatePlayButton();
        win.Loaded += (s, e) =>
        {
            win.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (setupDone)
                {
                    RestoreSession();
                    RefreshQueue();
                    UpdateNowFav();
                    SelectNow(true);
                }
            }), DispatcherPriority.Background);
        };
        ShowPage(page);
        if (!setupDone) ShowSetup(false);
        return win;
    }

    // =====================================================================
    // ikon
    void SetIcon()
    {
        try
        {
            System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
            Stream s = null;
            foreach (string n in asm.GetManifestResourceNames())
            {
                if (n.EndsWith("logo2.png", StringComparison.OrdinalIgnoreCase))
                {
                    s = asm.GetManifestResourceStream(n);
                    break;
                }
            }
            if (s == null)
            {
                string f = Path.Combine(baseDir, "logo2.png");
                if (File.Exists(f)) s = File.OpenRead(f);
            }
            if (s == null) return;
            using (s)
            {
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.StreamSource = s;
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = 256;
                b.EndInit();
                b.Freeze();
                win.Icon = b;
            }
        }
        catch { }
    }

    // =====================================================================
    // tálca-előnézet gombok
    static bool SysLight()
    {
        try
        {
            object v = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            return v is int && (int)v == 1;
        }
        catch { return false; }
    }

    static ImageSource GlyphImg(string glyph, Color c)
    {
        int sz = 32;
        DrawingVisual dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            FormattedText ft = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe MDL2 Assets"), 20, new SolidColorBrush(c));
            dc.DrawText(ft, new Point((sz - ft.Width) / 2, (sz - ft.Height) / 2));
        }
        RenderTargetBitmap rtb = new RenderTargetBitmap(sz, sz, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    void SetupThumbs()
    {
        try
        {
            Color c = SysLight() ? Color.FromRgb(30, 30, 30) : Colors.White;
            imgPrev = GlyphImg("\uE892", c);
            imgNext = GlyphImg("\uE893", c);
            imgPlay = GlyphImg("\uE768", c);
            imgPause = GlyphImg("\uE769", c);

            TaskbarItemInfo tii = new TaskbarItemInfo();
            thumbPrev = new ThumbButtonInfo();
            thumbPrev.Description = "Előző";
            thumbPrev.ImageSource = imgPrev;
            thumbPrev.Click += (s, e) => Prev();
            thumbPlay = new ThumbButtonInfo();
            thumbPlay.Description = "Lejátszás";
            thumbPlay.ImageSource = imgPlay;
            thumbPlay.Click += (s, e) => TogglePlay();
            thumbNext = new ThumbButtonInfo();
            thumbNext.Description = "Következő";
            thumbNext.ImageSource = imgNext;
            thumbNext.Click += (s, e) => Next(false);
            tii.ThumbButtonInfos.Add(thumbPrev);
            tii.ThumbButtonInfos.Add(thumbPlay);
            tii.ThumbButtonInfos.Add(thumbNext);
            win.TaskbarItemInfo = tii;
        }
        catch { }
    }

    // =====================================================================
    // indítás a rendszerrel
    bool IsStartupOn()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
            {
                return k != null && k.GetValue(RunName) != null;
            }
        }
        catch { return false; }
    }

    bool SetStartup(bool on)
    {
        try
        {
            Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k == null) k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            if (k == null) return false;
            try
            {
                if (on) k.SetValue(RunName, "\"" + exePath + "\" --startup");
                else k.DeleteValue(RunName, false);
            }
            finally { k.Close(); }
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("Az automatikus indítás beállítása nem sikerült: " + ex.Message);
            return false;
        }
    }

    // =====================================================================
    // smooth scroll
    static ScrollViewer FindScroller(DependencyObject d)
    {
        while (d != null)
        {
            ScrollViewer sv = d as ScrollViewer;
            if (sv != null && sv.ScrollableHeight > 0 && sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled) return sv;
            d = ParentOf(d);
        }
        return null;
    }

    void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || (Keyboard.Modifiers & ModifierKeys.Control) != 0) return;
        ScrollViewer sv = FindScroller(e.OriginalSource as DependencyObject);
        if (sv == null) return;
        ScrollState s;
        if (!scr.TryGetValue(sv, out s))
        {
            s = new ScrollState();
            s.Cur = sv.VerticalOffset;
            s.Target = s.Cur;
            scr[sv] = s;
        }
        s.Target = Math.Max(0, Math.Min(sv.ScrollableHeight, s.Target - e.Delta * 0.9));
        if (!scrollHooked)
        {
            lastRender = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRender;
            scrollHooked = true;
        }
        e.Handled = true;
    }

    void OnRender(object sender, EventArgs ea)
    {
        RenderingEventArgs re = ea as RenderingEventArgs;
        double dt = 0.016;
        if (re != null)
        {
            if (re.RenderingTime == lastRender) return;
            if (lastRender != TimeSpan.Zero) dt = (re.RenderingTime - lastRender).TotalSeconds;
            lastRender = re.RenderingTime;
        }
        if (dt > 0.1) dt = 0.1;
        if (dt <= 0) dt = 0.016;
        double k = 1 - Math.Exp(-dt * 10);
        foreach (ScrollViewer sv in scr.Keys.ToList())
        {
            ScrollState s = scr[sv];
            if (!sv.IsVisible) { scr.Remove(sv); continue; }
            s.Target = Math.Min(s.Target, sv.ScrollableHeight);
            double diff = s.Target - s.Cur;
            if (Math.Abs(diff) < 0.4)
            {
                s.Cur = s.Target;
                sv.ScrollToVerticalOffset(s.Cur);
                scr.Remove(sv);
                continue;
            }
            s.Cur += diff * k;
            sv.ScrollToVerticalOffset(s.Cur);
        }
        if (scr.Count == 0)
        {
            CompositionTarget.Rendering -= OnRender;
            scrollHooked = false;
        }
    }

    // =====================================================================
    // kijelölés követi a lejátszást
    void SelectNowIn(ListBox lb, bool scroll)
    {
        if (lb.SelectedItems.Count > 1) return;
        LibItem target = null;
        foreach (object o in lb.Items)
        {
            LibItem it = o as LibItem;
            if (it != null && it.Now) { target = it; break; }
        }
        if (target == null) return;
        if (!ReferenceEquals(lb.SelectedItem, target)) lb.SelectedItem = target;
        if (scroll)
        {
            ListBox l2 = lb;
            LibItem t2 = target;
            win.Dispatcher.BeginInvoke(new Action(() => { try { l2.ScrollIntoView(t2); } catch { } }), DispatcherPriority.Background);
        }
    }

    void SelectNow(bool scroll)
    {
        SelectNowIn(lbLib, scroll);
        SelectNowIn(lbListTracks, scroll);
        SelectNowIn(lbQueue, scroll);
    }

    // =====================================================================
    // mód
    void EnsureDirs()
    {
        try
        {
            Directory.CreateDirectory(musicDir); Directory.CreateDirectory(cacheDir); Directory.CreateDirectory(thumbDir);
            foreach (string f in Directory.GetFiles(cacheDir)) { try { File.Delete(f); } catch { } }
        }
        catch { }
    }

    void ApplyMode()
    {
        if (!playerMode) EnsureDirs();
        Visibility dl = playerMode ? Visibility.Collapsed : Visibility.Visible;
        Visibility pl = playerMode ? Visibility.Visible : Visibility.Collapsed;
        nav[0].Visibility = dl;
        pnlFormat.Visibility = dl;
        btnClearCache.Visibility = dl;
        btnUpdYt.Visibility = dl;
        btnOpenFolder2.Visibility = dl;
        pnlFolders.Visibility = pl;
        tbSub.Text = playerMode ? "Music Player" : "Downloader Player";
        tbSideTitle.Text = playerMode ? "KÖNYVTÁR" : "TÁRHELY";
        tbPlayTitle.Text = playerMode ? "Lejátszás" : "Lejátszás és letöltés";
        tbModeInfo.Text = playerMode ? "Mód: 🎧 Zenelejátszó" : "Mód: ⬇ Letöltő és lejátszó";
        tbPaths.Text = playerMode
            ? "Adatok (listák, beállítások): " + dataDir
            : "Zenék: " + musicDir + "\nAdatok: " + dataDir;
        tbListEmpty.Text = playerMode
            ? "A lista üres – a Könyvtárban a ＋ gombbal adhatsz hozzá számokat."
            : "A lista üres – a Könyvtárban vagy a Keresésben a ＋ gombbal adhatsz hozzá számokat.";
        if (playerMode && page == 0) page = 1;
        FillFolderList(spFolders);
        SetupWatchers();
        RefreshLibrary(true);
        RefreshLists();
        UpdateStorage();
        UpdateToggles();
    }

    List<string> LibDirs()
    {
        List<string> l = new List<string>();
        if (playerMode) { foreach (string f in folders) if (Directory.Exists(f)) l.Add(f); }
        else if (Directory.Exists(musicDir)) l.Add(musicDir);
        return l;
    }

    static bool IsAudio(string f)
    {
        return Array.IndexOf(Exts, Path.GetExtension(f).ToLower()) >= 0;
    }

    List<string> ScanAudio()
    {
        List<string> res = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string d in LibDirs()) Walk(d, playerMode, res, seen, 0);
        return res;
    }

    void Walk(string dir, bool deep, List<string> res, HashSet<string> seen, int depth)
    {
        try
        {
            foreach (string f in Directory.GetFiles(dir))
                if (IsAudio(f) && seen.Add(f)) res.Add(f);
        }
        catch { }
        if (!deep || depth > 12) return;
        try
        {
            foreach (string d in Directory.GetDirectories(dir)) Walk(d, deep, res, seen, depth + 1);
        }
        catch { }
    }

    void SetupWatchers()
    {
        foreach (FileSystemWatcher w in watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch { } }
        watchers.Clear();
        foreach (string d in LibDirs())
        {
            try
            {
                FileSystemWatcher w = new FileSystemWatcher(d);
                w.IncludeSubdirectories = playerMode;
                w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                FileSystemEventHandler h = (s, e) => FsEvent(e.FullPath);
                w.Created += h;
                w.Deleted += h;
                w.Renamed += (s, e) => FsEvent(e.FullPath);
                w.EnableRaisingEvents = true;
                watchers.Add(w);
            }
            catch { }
        }
    }

    void FsEvent(string path)
    {
        string ext = Path.GetExtension(path).ToLower();
        if (ext != "" && Array.IndexOf(TempExts, ext) >= 0) return;
        win.Dispatcher.BeginInvoke(new Action(() => { fsTimer.Stop(); fsTimer.Start(); }));
    }

    // =====================================================================
    // setup
    void ShowSetup(bool redo)
    {
        setupRedo = redo;
        sDark = dark; sAccent = accent; sCompat = compat; sPlayer = playerMode;
        sFolders = new List<string>(folders);
        modeChosen = redo;
        setupIdx = 0;
        tbSetModeWarn.Text = ""; tbSetFolderWarn.Text = "";
        btnSetCancel.Visibility = redo ? Visibility.Visible : Visibility.Collapsed;
        mainGrid.Visibility = Visibility.Collapsed;
        ovSetup.Visibility = Visibility.Visible;
        ShowStep();
    }

    void RestoreSnap()
    {
        dark = sDark; accent = sAccent; compat = sCompat; playerMode = sPlayer;
        folders = new List<string>(sFolders);
    }

    List<int> StepsFor()
    {
        return playerMode ? new List<int> { 0, 1, 2, 4, 5 } : new List<int> { 0, 1, 3, 4, 5 };
    }

    void ShowStep()
    {
        setupSteps = StepsFor();
        if (setupIdx >= setupSteps.Count) setupIdx = setupSteps.Count - 1;
        int s = setupSteps[setupIdx];
        for (int i = 0; i < 6; i++) st[i].Visibility = i == s ? Visibility.Visible : Visibility.Collapsed;
        btnSetBack.Visibility = setupIdx > 0 ? Visibility.Visible : Visibility.Hidden;
        bool last = setupIdx == setupSteps.Count - 1;
        btnSetNext.Content = last ? "Indulás  🚀" : (setupIdx == 0 ? "Kezdjük  →" : "Tovább  →");
        if (s == 2) { tbSetFolderWarn.Text = ""; FillFolderList(spSetFolders); }
        if (s == 5) tbSetSummary.Text = Summary();
        ShowDots();
        UpdateToggles();
    }

    void ShowDots()
    {
        spDots.Children.Clear();
        List<int> steps = StepsFor();
        for (int i = 0; i < steps.Count; i++)
        {
            bool active = i == setupIdx;
            Border b = new Border();
            b.Width = active ? 24 : 8;
            b.Height = 8;
            b.CornerRadius = new CornerRadius(4);
            b.Margin = new Thickness(3, 0, 3, 0);
            b.SetResourceReference(Border.BackgroundProperty, active ? "Accent" : "SubText");
            b.Opacity = active ? 1 : 0.35;
            spDots.Children.Add(b);
        }
    }

    string Summary()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Mód: " + (playerMode ? "🎧 Zenelejátszó" : "⬇ Letöltő és lejátszó"));
        if (playerMode) sb.AppendLine("Zenemappák: " + folders.Count + " db");
        else sb.AppendLine("Formátum: " + (compat ? "Kompatibilis (mp4)" : "Csak hang (m4a)"));
        sb.AppendLine("Téma: " + (dark ? "sötét" : "világos"));
        sb.Append("Mindent módosíthatsz a Beállításokban.");
        return sb.ToString();
    }

    void SetupNext()
    {
        int s = setupSteps[setupIdx];
        if (s == 1 && !modeChosen) { tbSetModeWarn.Text = "Válassz egy módot a folytatáshoz."; return; }
        if (s == 2)
        {
            folders = folders.Where(f => Directory.Exists(f)).ToList();
            if (folders.Count == 0) { tbSetFolderWarn.Text = "Adj hozzá legalább egy létező mappát."; FillFolderList(spSetFolders); return; }
        }
        if (setupIdx == setupSteps.Count - 1) { FinishSetup(); return; }
        setupIdx++;
        ShowStep();
    }

    void FinishSetup()
    {
        setupDone = true;
        ovSetup.Visibility = Visibility.Collapsed;
        mainGrid.Visibility = Visibility.Visible;
        if (!setupRedo) page = playerMode ? 1 : 0;
        ApplyMode();
        SaveSettings();
        ShowPage(page);
    }

    // =====================================================================
    // mappák
    void AddFolderDialog()
    {
        try
        {
            using (System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog())
            {
                d.Description = "Válaszd ki a zenéket tartalmazó mappát";
                if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) AddFolder(d.SelectedPath);
            }
        }
        catch (Exception ex) { SetStatus("Mappaválasztás hiba: " + ex.Message); }
    }

    void AddFolder(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            string root = Path.GetPathRoot(path);
            if (!SameP(path, root)) path = path.TrimEnd('\\', '/');
            if (folders.Any(f => SameP(f, path))) return;
            folders.Add(path);
            tbSetFolderWarn.Text = "";
            FoldersChanged();
        }
        catch { }
    }

    void FoldersChanged()
    {
        FillFolderList(spFolders);
        FillFolderList(spSetFolders);
        if (ovSetup.Visibility != Visibility.Visible)
        {
            SaveSettings();
            SetupWatchers();
            RefreshLibrary(true);
            UpdateStorage();
        }
    }

    void FillFolderList(StackPanel host)
    {
        host.Children.Clear();
        if (folders.Count == 0)
        {
            TextBlock t = new TextBlock();
            t.Text = "Még nincs mappa hozzáadva.";
            t.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            host.Children.Add(t);
            return;
        }
        foreach (string f in folders.ToList())
        {
            string path = f;
            Border b = new Border();
            b.CornerRadius = new CornerRadius(14);
            b.Padding = new Thickness(14, 6, 6, 6);
            b.Margin = new Thickness(0, 0, 0, 6);
            b.SetResourceReference(Border.BackgroundProperty, "Hover");
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock t = new TextBlock();
            t.Text = "📁  " + path + (Directory.Exists(path) ? "" : "   (nem található)");
            t.VerticalAlignment = VerticalAlignment.Center;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.ToolTip = path;
            g.Children.Add(t);
            Button x = new Button();
            x.Style = (Style)win.FindResource("IconBtn");
            x.Content = "\uE711";
            x.ToolTip = "Eltávolítás";
            x.Click += (s, e) => { folders.RemoveAll(q => SameP(q, path)); FoldersChanged(); };
            Grid.SetColumn(x, 1);
            g.Children.Add(x);
            b.Child = g;
            host.Children.Add(b);
        }
    }

    // =====================================================================
    // téma / üveg
    static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
    static SolidColorBrush B(string hex) { return new SolidColorBrush(C(hex)); }

    static Color Mix(Color a, Color b, double t)
    {
        return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }

    static LinearGradientBrush LG(Color a, Color b, bool horizontal)
    {
        LinearGradientBrush g = new LinearGradientBrush();
        g.StartPoint = new Point(0, 0);
        g.EndPoint = horizontal ? new Point(1, 0) : new Point(1, 1);
        g.GradientStops.Add(new GradientStop(a, 0));
        g.GradientStops.Add(new GradientStop(b, 1));
        return g;
    }

    static LinearGradientBrush LG(string a, string b) { return LG(C(a), C(b), false); }

    static LinearGradientBrush LG3(string a, string b, string c)
    {
        LinearGradientBrush g = new LinearGradientBrush();
        g.StartPoint = new Point(0, 0);
        g.EndPoint = new Point(1, 1);
        g.GradientStops.Add(new GradientStop(C(a), 0));
        g.GradientStops.Add(new GradientStop(C(b), 0.55));
        g.GradientStops.Add(new GradientStop(C(c), 1));
        return g;
    }

    static RadialGradientBrush Orb(Color c, byte alpha)
    {
        RadialGradientBrush r = new RadialGradientBrush();
        r.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, c.R, c.G, c.B), 0));
        r.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        return r;
    }

    void TryGlass()
    {
        hwnd = new WindowInteropHelper(win).Handle;
        int d = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, 20, ref d, 4);
        int type = 3;
        int hr = DwmSetWindowAttribute(hwnd, 38, ref type, 4);
        glass = (hr == 0);
        if (glass)
        {
            HwndSource src = HwndSource.FromHwnd(hwnd);
            src.CompositionTarget.BackgroundColor = Colors.Transparent;
            MARGINS m = new MARGINS { l = -1, r = -1, t = -1, b = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref m);
        }
    }

    void ApplyTheme()
    {
        ResourceDictionary r = win.Resources;
        Color ac = C(dark ? AccDark[accent] : AccLight[accent]);
        Color ac2 = Mix(ac, C("#B07CFF"), 0.5);
        r["Accent"] = new SolidColorBrush(ac);
        r["AccentGrad"] = LG(ac, ac2, true);
        r["OnAccent"] = B(dark ? "#101218" : "#FFFFFF");
        r["Sel"] = new SolidColorBrush(Color.FromArgb(0x55, ac.R, ac.G, ac.B));
        r["Orb1"] = Orb(ac, dark ? (byte)0x70 : (byte)0x66);
        r["Orb2"] = Orb(C("#B07CFF"), dark ? (byte)0x60 : (byte)0x55);
        r["Orb3"] = Orb(C("#33D6C0"), dark ? (byte)0x50 : (byte)0x55);
        if (dark)
        {
            r["Text"] = B("#F2F4F8"); r["SubText"] = B("#A9B0C0");
            r["Card"] = LG("#30FFFFFF", "#0FFFFFFF");
            r["CardBorder"] = LG("#70FFFFFF", "#18FFFFFF");
            r["Hover"] = B("#26FFFFFF");
            r["Sub"] = B("#12FFFFFF");
            r["OvlCard"] = B("#252A44");
            r["WinBg"] = glass ? (Brush)Brushes.Transparent : LG3("#12162B", "#0B1F2A", "#1A1030");
        }
        else
        {
            r["Text"] = B("#14161C"); r["SubText"] = B("#4B5263");
            r["Card"] = LG("#B8FFFFFF", "#6EFFFFFF");
            r["CardBorder"] = LG("#FFFFFFFF", "#66FFFFFF");
            r["Hover"] = B("#80FFFFFF");
            r["Sub"] = B("#55FFFFFF");
            r["OvlCard"] = B("#F4F6FC");
            r["WinBg"] = glass ? (Brush)Brushes.Transparent : LG3("#DCE8F8", "#EBE3F7", "#F8E6EE");
        }
        if (hwnd != IntPtr.Zero)
        {
            int d = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref d, 4);
        }
        for (int i = 0; i < 6; i++)
        {
            foreach (Border bd in new Border[] { acc[i], sacc[i] })
            {
                bd.Background = B(dark ? AccDark[i] : AccLight[i]);
                bd.BorderBrush = dark ? (Brush)Brushes.White : B("#14161C");
                bd.BorderThickness = new Thickness(i == accent ? 3 : 0);
            }
        }
        UpdateToggles();
    }

    void UpdateToggles()
    {
        btnDark.IsChecked = dark; btnLight.IsChecked = !dark;
        sBtnDark.IsChecked = dark; sBtnLight.IsChecked = !dark;
        btnFmtAudio.IsChecked = !compat; btnFmtCompat.IsChecked = compat;
        sBtnAudio.IsChecked = !compat; sBtnCompat.IsChecked = compat;
        mdPlayer.IsChecked = modeChosen && playerMode;
        mdDl.IsChecked = modeChosen && !playerMode;
        btnResume.IsChecked = resume;
        btnResume.Content = resume ? "✅  Bekapcsolva" : "⛔  Kikapcsolva";
        btnStartup.IsChecked = startupOn;
        btnStartup.Content = startupOn ? "✅  Bekapcsolva" : "⛔  Kikapcsolva";
        btnStartMin.IsChecked = startMin;
        btnStartMin.Content = startMin ? "✅  Bekapcsolva" : "⛔  Kikapcsolva";
    }

    void ShowPage(int i)
    {
        if (playerMode && i == 0) i = 1;
        page = i;
        for (int k = 0; k < 5; k++)
        {
            pg[k].Visibility = k == i ? Visibility.Visible : Visibility.Collapsed;
            nav[k].IsChecked = (k == i);
        }
        if (i == 4) UpdateStorage();
        if (i == 0 && lbResults.Items.Count == 0) RefreshHistory();
    }

    void ApplyWindowBounds()
    {
        try
        {
            if (winSetting == "") return;
            string[] p = winSetting.Split(',');
            if (p.Length < 5) return;
            double l = D(p[0], 0), t = D(p[1], 0), w = D(p[2], 0), h = D(p[3], 0);
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;
            if (w < win.MinWidth || h < win.MinHeight) return;
            if (l < vl - w + 150 || l > vl + vw - 150 || t < vt - 10 || t > vt + vh - 150) return;
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = l; win.Top = t; win.Width = w; win.Height = h;
            if (p[4] == "1") { win.WindowState = WindowState.Maximized; lastState = WindowState.Maximized; }
        }
        catch { }
    }

    IntPtr WndProc(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if (msg == 0x0312)
        {
            int id = wp.ToInt32();
            if (id == 9001) TogglePlay();
            else if (id == 9002) Next(false);
            else if (id == 9003) Prev();
            handled = true;
        }
        return IntPtr.Zero;
    }

    // =====================================================================
    // képek
    static Brush UrlBrush(string url)
    {
        BitmapImage b = new BitmapImage();
        b.BeginInit();
        b.UriSource = new Uri(url);
        b.DecodePixelWidth = 120;
        b.EndInit();
        ImageBrush ib = new ImageBrush(b);
        ib.Stretch = Stretch.UniformToFill;
        return ib;
    }

    static Brush FileBrush(string path)
    {
        try
        {
            BitmapImage b = new BitmapImage();
            b.BeginInit();
            b.UriSource = new Uri(path);
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.DecodePixelWidth = 120;
            b.EndInit();
            b.Freeze();
            ImageBrush ib = new ImageBrush(b);
            ib.Stretch = Stretch.UniformToFill;
            return ib;
        }
        catch { return null; }
    }

    static string ThumbUrl(string id) { return "https://i.ytimg.com/vi/" + id + "/mqdefault.jpg"; }

    Brush CoverFor(string id)
    {
        if (id == "") return null;
        string tf = Path.Combine(thumbDir, id + ".jpg");
        if (File.Exists(tf))
        {
            Brush b = FileBrush(tf);
            if (b != null) return b;
        }
        if (playerMode) return null;
        EnsureThumb(id);
        return UrlBrush(ThumbUrl(id));
    }

    void EnsureThumb(string id)
    {
        if (playerMode || thumbTried.Contains(id)) return;
        thumbTried.Add(id);
        string tf = Path.Combine(thumbDir, id + ".jpg");
        if (File.Exists(tf)) return;
        Task.Run(() =>
        {
            try
            {
                using (WebClient wc = new WebClient()) wc.DownloadFile(ThumbUrl(id), tf + ".tmp");
                File.Move(tf + ".tmp", tf);
            }
            catch { }
        });
    }

    // =====================================================================
    // mentések
    static double D(string v, double def)
    {
        double r;
        return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : def;
    }

    static int I(string v, int def)
    {
        int r;
        return int.TryParse(v, out r) ? r : def;
    }

    Dictionary<string, string> ReadKV(string file)
    {
        Dictionary<string, string> d = new Dictionary<string, string>();
        try
        {
            if (File.Exists(file))
                foreach (string l in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int i = l.IndexOf('=');
                    if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1);
                }
        }
        catch { }
        return d;
    }

    void LoadSettings()
    {
        Dictionary<string, string> kv = ReadKV(settingsFile);
        string v;
        if (kv.TryGetValue("theme", out v)) dark = v != "light";
        if (kv.TryGetValue("volume", out v))
        {
            vol = Math.Max(0, Math.Min(1, D(v, 0.8)));
            if (!kv.ContainsKey("volv"))
            {
                // régi (lineáris) hangerő átszámítása az új görbére, hogy ugyanolyan hangos maradjon
                vol = Math.Min(1, Math.Pow(vol / MaxGain, 1.0 / 3.0));
            }
        }
        if (kv.TryGetValue("compat", out v)) compat = v == "1";
        if (kv.TryGetValue("accent", out v)) { int a = I(v, 0); if (a >= 0 && a < 6) accent = a; }
        if (kv.TryGetValue("resume", out v)) resume = v != "0";
        if (kv.TryGetValue("shuffle", out v)) shuffle = v == "1";
        if (kv.TryGetValue("repeat", out v)) { int r = I(v, 0); if (r >= 0 && r < 3) repeat = r; }
        if (kv.TryGetValue("sort", out v)) { int r = I(v, 0); if (r >= 0 && r < SortNames.Length) sortMode = r; }
        if (kv.TryGetValue("page", out v)) { int r = I(v, 0); if (r >= 0 && r < 5) page = r; }
        if (kv.TryGetValue("win", out v)) winSetting = v;
        if (kv.TryGetValue("mode", out v)) playerMode = v == "player";
        if (kv.TryGetValue("folders", out v)) folders = v.Split('|').Where(x => x.Trim() != "").ToList();
        if (kv.TryGetValue("startmin", out v)) startMin = v != "0";
        if (kv.TryGetValue("setup", out v)) setupDone = v == "1";
        else if (kv.Count > 0 || File.Exists(listsFile))
        {
            // v1-es felhasználó: nincs setup, marad letöltő módban
            setupDone = true;
            playerMode = false;
        }
        modeChosen = setupDone;
    }

    void SaveSettings()
    {
        try
        {
            Rect rb = win.WindowState == WindowState.Normal
                ? new Rect(win.Left, win.Top, win.Width, win.Height) : win.RestoreBounds;
            WindowState ws = win.WindowState == WindowState.Minimized ? lastState : win.WindowState;
            string w = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4}",
                rb.Left, rb.Top, rb.Width, rb.Height, ws == WindowState.Maximized ? 1 : 0);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("setup=" + (setupDone ? "1" : "0"));
            sb.AppendLine("mode=" + (playerMode ? "player" : "dl"));
            sb.AppendLine("folders=" + string.Join("|", folders.ToArray()));
            sb.AppendLine("theme=" + (dark ? "dark" : "light"));
            sb.AppendLine("volume=" + vol.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("volv=3");
            sb.AppendLine("compat=" + (compat ? "1" : "0"));
            sb.AppendLine("accent=" + accent);
            sb.AppendLine("resume=" + (resume ? "1" : "0"));
            sb.AppendLine("startmin=" + (startMin ? "1" : "0"));
            sb.AppendLine("shuffle=" + (shuffle ? "1" : "0"));
            sb.AppendLine("repeat=" + repeat);
            sb.AppendLine("sort=" + sortMode);
            sb.AppendLine("page=" + page);
            sb.AppendLine("win=" + w);
            File.WriteAllText(settingsFile, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadLists()
    {
        lists.Clear();
        try
        {
            if (File.Exists(listsFile))
            {
                PlayList cur = null;
                foreach (string l in File.ReadAllLines(listsFile, Encoding.UTF8))
                {
                    if (l.Length == 0) continue;
                    if (l[0] == '#') { cur = new PlayList(l.Substring(1)); lists.Add(cur); }
                    else if (cur != null) cur.Files.Add(FullP(l));
                }
            }
        }
        catch { }
        favList = lists.FirstOrDefault(p => p.Name == FavName);
        if (favList == null) favList = new PlayList(FavName);
        else lists.Remove(favList);
        favList.Special = true;
        lists.Insert(0, favList);
    }

    void SaveLists()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (PlayList p in lists)
            {
                sb.AppendLine("#" + p.Name);
                foreach (string f in p.Files) sb.AppendLine(f);
            }
            File.WriteAllText(listsFile, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadMeta()
    {
        meta.Clear();
        try
        {
            if (!File.Exists(metaFile)) return;
            foreach (string l in File.ReadAllLines(metaFile, Encoding.UTF8))
            {
                string[] p = l.Split('\t');
                if (p.Length >= 3) meta[p[0]] = new string[] { p[1], p[2], p.Length >= 4 ? p[3] : "" };
            }
        }
        catch { }
    }

    void SaveMeta()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string[]> kv in meta)
                sb.AppendLine(kv.Key + "\t" + kv.Value[0].Replace('\t', ' ') + "\t" + kv.Value[1].Replace('\t', ' ') + "\t" + kv.Value[2]);
            File.WriteAllText(metaFile, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadDurs()
    {
        durs.Clear();
        try
        {
            if (!File.Exists(durFile)) return;
            foreach (string l in File.ReadAllLines(durFile, Encoding.UTF8))
            {
                int i = l.LastIndexOf('\t');
                if (i > 0) durs[l.Substring(0, i)] = D(l.Substring(i + 1), 0);
            }
        }
        catch { }
    }

    void SaveDurs()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, double> kv in durs)
                sb.AppendLine(kv.Key + "\t" + kv.Value.ToString("0.0", CultureInfo.InvariantCulture));
            File.WriteAllText(durFile, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    void RecordDur(string path, double secs)
    {
        if (secs <= 0) return;
        double old;
        if (durs.TryGetValue(path, out old) && Math.Abs(old - secs) < 1) return;
        durs[path] = secs;
        foreach (ListBox lb in new ListBox[] { lbLib, lbListTracks, lbQueue })
            foreach (object o in lb.Items)
            {
                LibItem it = o as LibItem;
                if (it != null && SameP(it.Path, path)) { it.DurSec = secs; it.Dur = Fmt(secs); }
            }
    }

    void LoadHistory()
    {
        history.Clear();
        try { if (File.Exists(histFile)) history.AddRange(File.ReadAllLines(histFile, Encoding.UTF8).Where(x => x.Trim() != "")); }
        catch { }
    }

    void SaveHistory()
    {
        try { File.WriteAllLines(histFile, history.ToArray(), Encoding.UTF8); } catch { }
    }

    void AddHistory(string q)
    {
        history.RemoveAll(x => string.Equals(x, q, StringComparison.CurrentCultureIgnoreCase));
        history.Insert(0, q);
        if (history.Count > 10) history.RemoveRange(10, history.Count - 10);
        SaveHistory();
        RefreshHistory();
    }

    void RefreshHistory()
    {
        wpHist.Children.Clear();
        foreach (string h in history)
        {
            string q = h;
            Button b = new Button();
            b.Content = q;
            b.Padding = new Thickness(14, 6, 14, 6);
            b.Margin = new Thickness(0, 0, 8, 8);
            b.Click += (s, e) => { tbQuery.Text = q; DoSearch(); };
            wpHist.Children.Add(b);
        }
        spHistory.Visibility = history.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void SaveSession()
    {
        try
        {
            if (!setupDone) return;
            if (previewMode) return;
            if (play.Count == 0) { if (File.Exists(sessionFile)) File.Delete(sessionFile); return; }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("cur=" + (curFile != null ? curFile : ""));
            sb.AppendLine("sec=" + mp.Position.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture));
            sb.AppendLine("playing=" + ((isPlaying || resumePlay) ? "1" : "0"));
            foreach (string f in play) sb.AppendLine("q=" + f);
            if (shuffle) foreach (string f in orig) sb.AppendLine("o=" + f);
            File.WriteAllText(sessionFile, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    void RestoreSession()
    {
        if (!resume || !File.Exists(sessionFile)) return;
        try
        {
            List<string> q = new List<string>(), o = new List<string>();
            string cur = "";
            double sec = 0;
            bool playing = false;
            foreach (string l in File.ReadAllLines(sessionFile, Encoding.UTF8))
            {
                int i = l.IndexOf('=');
                if (i < 0) continue;
                string k = l.Substring(0, i), v = l.Substring(i + 1);
                if (k == "q") q.Add(v);
                else if (k == "o") o.Add(v);
                else if (k == "cur") cur = v;
                else if (k == "sec") sec = D(v, 0);
                else if (k == "playing") playing = v == "1";
            }

            Func<string, bool> valid = p =>
            {
                try { return File.Exists(p) && new FileInfo(p).Length > 1024; }
                catch { return false; }
            };

            play = q.Select(x => FullP(x)).Where(valid).ToList();
            if (play.Count == 0)
            {
                try { File.Delete(sessionFile); } catch { }
                return;
            }
            orig = o.Count > 0 ? o.Select(x => FullP(x)).Where(valid).ToList() : new List<string>(play);
            if (orig.Count != play.Count) orig = new List<string>(play);

            string curPath = cur != "" ? FullP(cur) : null;
            int ci = curPath != null ? play.FindIndex(x => string.Equals(x, curPath, StringComparison.OrdinalIgnoreCase)) : -1;
            if (ci < 0) { ci = 0; sec = 0; playing = false; }
            pos = ci;

            string f = play[pos];
            curFile = f;
            previewMode = false;
            resumeSeek = sec;
            resumePlay = false;

            try
            {
                mp.Open(new Uri(f));
            }
            catch (Exception ex)
            {
                SetStatus("Session hiba (Open): " + ex.Message);
                resumeSeek = 0;
                return;
            }

            // a lejátszás a MediaOpened eseményben indul el, amint a fájl betöltődött
            resumePlay = playing;
            isPlaying = false;

            LibItem it = MakeLib(f, true);
            SetNow(it.Title, it.Artist, it.Cover);
            SetStatus(playing ? "Folytatás onnan, ahol abbahagytad." : "Utolsó szám betöltve.");
            UpdatePlayButton();
        }
        catch (Exception ex)
        {
            SetStatus("Session visszaállítás hiba: " + ex.Message);
            try { File.Delete(sessionFile); } catch { }
        }
    }

    // =====================================================================
    // yt-dlp (csak letöltő módban)
    async Task<bool> EnsureYtDlp()
    {
        if (playerMode) return false;
        if (File.Exists(ytdlp)) return true;
        SetStatus("yt-dlp letöltése (egyszeri, kb. 18 MB)...");
        try
        {
            await Task.Run(() =>
            {
                using (WebClient wc = new WebClient())
                    wc.DownloadFile("https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe", ytdlp + ".tmp");
                File.Move(ytdlp + ".tmp", ytdlp);
            });
            SetStatus("yt-dlp kész.");
            return true;
        }
        catch (Exception ex)
        {
            SetStatus("Nem sikerült letölteni a yt-dlp-t: " + ex.Message);
            return false;
        }
    }

    string Run(string args, Action<string> onLine) { return Run(args, onLine, 0); }

    string Run(string args, Action<string> onLine, int mode)
    {
        ProcessStartInfo psi = new ProcessStartInfo(ytdlp, args);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.UTF8;
        psi.StandardErrorEncoding = Encoding.UTF8;
        psi.WorkingDirectory = baseDir;
        StringBuilder sb = new StringBuilder();
        if (mode == 0) lastErr = "";
        Process p = new Process();
        p.StartInfo = psi;
        p.ErrorDataReceived += (s, e) => { if (mode == 0 && !string.IsNullOrEmpty(e.Data)) lastErr = e.Data; };
        try
        {
            p.Start();
            lock (running) running.Add(p);
            if (mode == 1) enrichProc = p;
            p.BeginErrorReadLine();
            string line;
            while ((line = p.StandardOutput.ReadLine()) != null)
            {
                sb.AppendLine(line);
                if (onLine != null) onLine(line);
            }
            p.WaitForExit();
        }
        catch (Exception ex) { if (mode == 0) lastErr = ex.Message; }
        finally
        {
            lock (running) running.Remove(p);
            try { p.Dispose(); } catch { }
        }
        return sb.ToString();
    }

    void KillEnrich()
    {
        try { if (enrichProc != null && !enrichProc.HasExited) enrichProc.Kill(); } catch { }
    }

    void KillAll()
    {
        Process[] ps;
        lock (running) ps = running.ToArray();
        foreach (Process p in ps) { try { if (!p.HasExited) p.Kill(); } catch { } }
    }

    string FormatSel()
    {
        return compat
            ? "18/best[ext=mp4][height<=480]/bestaudio[ext=m4a]"
            : "bestaudio[ext=m4a]/18/best[ext=mp4][height<=480]";
    }

    static string CleanArtist(string a)
    {
        a = (a ?? "").Trim();
        if (a == "NA" || a == "None") return "";
        return Regex.Replace(a, @"\s*-\s*Topic$", "");
    }

    async void UpdateYtDlp()
    {
        if (!await EnsureYtDlp()) return;
        SetStatus("yt-dlp frissítése...");
        string o = await Task.Run(() => Run("-U", null));
        string[] ls = o.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        SetStatus(ls.Length > 0 ? ls[ls.Length - 1].Trim() : "Kész.");
        UpdateStorage();
    }

    List<Song> ParseSongs(string o)
    {
        List<Song> l = new List<Song>();
        HashSet<string> seen = new HashSet<string>();
        foreach (string raw in o.Split('\n'))
        {
            string line = raw.Trim();
            if (line == "") continue;
            string[] p = line.Split(new string[] { "|||" }, StringSplitOptions.None);
            if (p.Length < 4) continue;
            if (p[0].Length != 11 || !seen.Add(p[0])) continue;
            double secs;
            string dur = "";
            if (!double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out secs)) secs = 0;
            if (secs > 0) dur = Fmt(secs);
            Song t = new Song();
            t.Id = p[0];
            t.Title = p[1];
            t.Artist = CleanArtist(p[2]);
            t.Dur = dur;
            t.DurSec = secs;
            t.Cover = UrlBrush(ThumbUrl(p[0]));
            l.Add(t);
        }
        return l;
    }

    async void DoSearch()
    {
        if (playerMode) return;
        string q = tbQuery.Text.Trim();
        if (q == "") return;
        AddHistory(q);
        int gen = ++searchGen;
        KillEnrich();
        if (!await EnsureYtDlp()) return;
        SetStatus("Keresés...");
        string common = " --flat-playlist --playlist-end 15 --encoding utf-8 --no-warnings --print \"%(id)s|||%(title)s|||%(artists.0,artist,creator,uploader,channel)s|||%(duration)s\" ";
        string url1 = "\"https://music.youtube.com/search?q=" + Uri.EscapeDataString(q) + "&sp=EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D\"";
        string o = await Task.Run(() => Run(common + url1, null));
        List<Song> res = ParseSongs(o);
        if (res.Count == 0)
        {
            string url2 = "\"ytsearch15:" + q.Replace("\"", "") + "\"";
            o = await Task.Run(() => Run(common + url2, null));
            res = ParseSongs(o);
        }
        if (gen != searchGen) return;
        HashSet<string> have = LibIds();
        lbResults.Items.Clear();
        foreach (Song t in res)
        {
            if (have.Contains(t.Id)) t.Badge = "✓ Letöltve";
            lbResults.Items.Add(t);
        }
        spEmpty.Visibility = res.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        SetStatus(res.Count > 0 ? res.Count + " találat." : "Nincs találat. " + lastErr);
        Enrich(res, gen);
    }

    async void Enrich(List<Song> res, int gen)
    {
        if (res.Count == 0) return;
        StringBuilder sb = new StringBuilder();
        foreach (Song t in res)
            if (t.Artist == "") sb.Append(" https://www.youtube.com/watch?v=" + t.Id);
        if (sb.Length == 0) return;
        string args = "--ignore-errors --no-playlist --no-warnings --encoding utf-8 --print \"%(id)s|||%(artists.0,artist,creator,uploader,channel)s\"" + sb.ToString();
        await Task.Run(() => Run(args, line =>
        {
            string[] p = line.Split(new string[] { "|||" }, StringSplitOptions.None);
            if (p.Length < 2) return;
            string id = p[0].Trim();
            string a = CleanArtist(p[1]);
            UI(() =>
            {
                if (gen != searchGen) return;
                foreach (Song s in lbResults.Items.Cast<Song>())
                    if (s.Id == id && a != "") s.Artist = a;
            });
        }, 1));
    }

    string FetchArtist(string id)
    {
        string o = Run("--no-playlist --no-warnings --encoding utf-8 --print \"%(artists.0,artist,creator,uploader,channel)s\" https://www.youtube.com/watch?v=" + id, null, 2);
        return CleanArtist(o.Split('\n')[0]);
    }

    string FindFile(string dir, string pattern)
    {
        try
        {
            foreach (string f in Directory.GetFiles(dir, pattern))
                if (IsAudio(f)) return f;
        }
        catch { }
        return null;
    }

    string GetPreviewFile(string id)
    {
        string f = FindFile(musicDir, "*[" + id + "]*");
        if (f != null) return f;
        f = FindFile(cacheDir, "p_" + id + ".*");
        if (f != null) return f;
        Run("-f \"" + FormatSel() + "\" --no-playlist --no-warnings --encoding utf-8 -o \""
            + Path.Combine(cacheDir, "p_%(id)s.%(ext)s") + "\" https://www.youtube.com/watch?v=" + id, null);
        return FindFile(cacheDir, "p_" + id + ".*");
    }

    async void DoPreview(Song t)
    {
        if (t == null) { SetStatus("Válassz ki egy találatot."); return; }
        if (!await EnsureYtDlp()) return;
        int gen = ++previewGen;
        SetStatus("Előnézet betöltése...");
        string id = t.Id;
        string file = await Task.Run(() => GetPreviewFile(id));
        if (gen != previewGen) return;
        if (file == null)
        {
            SetStatus("Az előnézet nem sikerült: " + lastErr);
            return;
        }
        previewMode = true;
        curFile = null;
        resumeSeek = 0;
        resumePlay = false;
        SetNow(t.Title, t.Artist, t.Cover);
        mp.Open(new Uri(file));
        mp.Play();
        isPlaying = true;
        UpdatePlayButton();
        UpdateNowFav();
        MarkNow();
        SetStatus("Előnézet játszik (20 mp).");
    }

    HashSet<string> LibIds()
    {
        HashSet<string> h = new HashSet<string>();
        try
        {
            foreach (string f in Directory.GetFiles(musicDir))
            {
                Match m = Regex.Match(Path.GetFileNameWithoutExtension(f), @"\[([\w-]{11})\]$");
                if (m.Success) h.Add(m.Groups[1].Value);
            }
        }
        catch { }
        return h;
    }

    void EnqueueDownload(Song s, PlayList addTo)
    {
        if (playerMode) return;
        string existing = FindFile(musicDir, "*[" + s.Id + "]*");
        if (existing != null)
        {
            s.Badge = "✓ Letöltve";
            if (addTo != null) AddFilesToList(addTo, new List<string> { existing });
            return;
        }
        if (addTo != null) addAfter[s.Id] = addTo;
        if (dlQueue.Any(x => x.Id == s.Id) || (dlCurrent != null && dlCurrent.Id == s.Id)) return;
        s.Badge = "⏳ Sorban";
        dlQueue.Enqueue(s);
        UpdateDlInfo();
        if (!dlBusy) ProcessDownloads();
    }

    void UpdateDlInfo()
    {
        if (dlBusy)
        {
            tbSideDl.Text = "⬇ Letöltés: " + (dlQueue.Count + (dlCurrent != null ? 1 : 0)) + " szám";
            tbSideDl.Visibility = Visibility.Visible;
        }
        else tbSideDl.Visibility = Visibility.Collapsed;
    }

    async void ProcessDownloads()
    {
        dlBusy = true;
        bool ok = await EnsureYtDlp();
        if (!ok)
        {
            foreach (Song q in dlQueue) q.Badge = "";
            dlQueue.Clear();
            dlBusy = false;
            UpdateDlInfo();
            return;
        }
        while (dlQueue.Count > 0)
        {
            dlCurrent = dlQueue.Dequeue();
            UpdateDlInfo();
            await DownloadOne(dlCurrent);
        }
        dlCurrent = null;
        dlBusy = false;
        UpdateDlInfo();
        RefreshLibrary(true);
        UpdateStorage();
    }

    async Task DownloadOne(Song s)
    {
        string id = s.Id, title = s.Title, artist = s.Artist;
        s.Badge = "⬇ 0%";
        if (artist == "") artist = await Task.Run(() => FetchArtist(id));
        string args = "-f \"" + FormatSel() + "\" --no-playlist --newline --encoding utf-8 --no-warnings --windows-filenames --trim-filenames 120 -o \""
            + Path.Combine(musicDir, "%(title)s [%(id)s].%(ext)s") + "\" https://www.youtube.com/watch?v=" + id;
        SetStatus("Letöltés: " + title);
        await Task.Run(() => Run(args, line =>
        {
            if (line.StartsWith("[download]") && line.Contains("%"))
            {
                Match m = Regex.Match(line, @"(\d+(?:\.\d+)?)%");
                if (m.Success)
                {
                    int pct = (int)D(m.Groups[1].Value, 0);
                    UI(() => { s.Badge = "⬇ " + pct + "%"; SetStatus("Letöltés: " + title + "  " + pct + "%"); });
                }
            }
        }, 0));
        string found = FindFile(musicDir, "*[" + id + "]*");
        if (found != null)
        {
            meta[id] = new string[] { artist ?? "", title ?? "", s.DurSec > 0 ? s.DurSec.ToString(CultureInfo.InvariantCulture) : "" };
            SaveMeta();
            await Task.Run(() =>
            {
                try
                {
                    using (WebClient wc = new WebClient())
                        wc.DownloadFile(ThumbUrl(id), Path.Combine(thumbDir, id + ".jpg"));
                }
                catch { }
            });
            s.Badge = "✓ Letöltve";
            SetStatus("Letöltve: " + title);
            PlayList pl;
            if (addAfter.TryGetValue(id, out pl))
            {
                addAfter.Remove(id);
                AddFilesToList(pl, new List<string> { found });
            }
        }
        else
        {
            s.Badge = "✗ Hiba";
            SetStatus("A letöltés nem sikerült. " + lastErr);
        }
    }

    async void FillMissingMeta()
    {
        if (playerMode || metaFilled || !File.Exists(ytdlp)) return;
        List<string> ids = new List<string>();
        try
        {
            foreach (string f in Directory.GetFiles(musicDir))
            {
                Match m = Regex.Match(Path.GetFileNameWithoutExtension(f), @"\[([\w-]{11})\]$");
                if (!m.Success) continue;
                string id = m.Groups[1].Value;
                string[] md;
                if (!meta.TryGetValue(id, out md) || md[0] == "" || md[2] == "") ids.Add(id);
            }
        }
        catch { }
        if (ids.Count == 0) return;
        metaFilled = true;
        if (ids.Count > 60) ids = ids.Take(60).ToList();
        StringBuilder sb = new StringBuilder();
        foreach (string id in ids) sb.Append(" https://www.youtube.com/watch?v=" + id);
        string args = "--ignore-errors --no-playlist --no-warnings --encoding utf-8 --print \"%(id)s|||%(artists.0,artist,creator,uploader,channel)s|||%(title)s|||%(duration)s\"" + sb.ToString();
        List<string[]> got = new List<string[]>();
        await Task.Run(() => Run(args, line =>
        {
            string[] p = line.Split(new string[] { "|||" }, StringSplitOptions.None);
            if (p.Length >= 4) lock (got) got.Add(p);
        }, 2));
        bool any = false;
        foreach (string[] p in got)
        {
            string id = p[0].Trim();
            if (id.Length != 11) continue;
            string artist = CleanArtist(p[1]);
            string title = p[2].Trim() == "NA" ? "" : p[2].Trim();
            double ds = D(p[3], 0);
            string[] old;
            if (meta.TryGetValue(id, out old))
            {
                if (artist == "") artist = old[0];
                if (title == "") title = old[1];
                if (ds <= 0) ds = D(old[2], 0);
            }
            meta[id] = new string[] { artist, title, ds > 0 ? ds.ToString(CultureInfo.InvariantCulture) : "" };
            any = true;
            foreach (ListBox lb in new ListBox[] { lbLib, lbListTracks, lbQueue })
                foreach (object o in lb.Items)
                {
                    LibItem it = o as LibItem;
                    if (it == null || it.Id != id) continue;
                    it.Artist = artist;
                    if (title != "") it.Title = title;
                    if (ds > 0) { it.DurSec = ds; it.Dur = Fmt(ds); }
                }
        }
        if (any) SaveMeta();
    }

    // =====================================================================
    // könyvtár
    LibItem MakeLib(string path, bool withCover)
    {
        LibItem it = new LibItem();
        it.Path = path;
        it.FileName = System.IO.Path.GetFileName(path);
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        Match m = Regex.Match(name, @"\[([\w-]{11})\]$");
        it.Id = m.Success ? m.Groups[1].Value : "";
        it.Title = Regex.Replace(name, @"\s*\[[\w-]{11}\]$", "");
        it.Artist = "";
        it.Dur = "";
        it.SizeText = "";
        string[] md = null;
        bool hasMeta = it.Id != "" && meta.TryGetValue(it.Id, out md);
        if (playerMode && !hasMeta)
        {
            int di = it.Title.IndexOf(" - ");
            if (di > 0 && di < it.Title.Length - 3)
            {
                string a = it.Title.Substring(0, di).Trim();
                if (a != "" && !Regex.IsMatch(a, @"^\d+$"))
                {
                    it.Artist = a;
                    it.Title = it.Title.Substring(di + 3).Trim();
                }
            }
        }
        if (hasMeta)
        {
            it.Artist = md[0];
            if (md[1] != "") it.Title = md[1];
            double ds = D(md[2], 0);
            if (ds > 0) { it.DurSec = ds; it.Dur = Fmt(ds); }
        }
        double dd;
        if (it.DurSec <= 0 && durs.TryGetValue(path, out dd) && dd > 0) { it.DurSec = dd; it.Dur = Fmt(dd); }
        try
        {
            FileInfo fi = new FileInfo(path);
            if (fi.Exists) { it.Size = fi.Length; it.Created = fi.LastWriteTime; it.SizeText = Bytes(fi.Length); }
        }
        catch { }
        it.Fav = InPl(favList, path);
        it.Now = !previewMode && curFile != null && string.Equals(curFile, path, StringComparison.OrdinalIgnoreCase);
        if (withCover) it.Cover = CoverFor(it.Id);
        return it;
    }

    void RefreshLibrary(bool rescan)
    {
        if (rescan) libPaths = ScanAudio();
        lbLib.Items.Clear();
        List<LibItem> all = new List<LibItem>();
        string flt = tbFilter.Text.Trim().ToLower();
        int total = libPaths.Count;
        foreach (string f in libPaths)
        {
            LibItem it = MakeLib(f, false);
            if (flt != "" && (it.Title + " " + it.Artist).ToLower().IndexOf(flt) < 0) continue;
            all.Add(it);
        }
        IEnumerable<LibItem> sorted;
        if (sortMode == 1) sorted = all.OrderBy(i => i.Artist, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase);
        else if (sortMode == 2) sorted = all.OrderByDescending(i => i.Created);
        else if (sortMode == 3) sorted = all.OrderByDescending(i => i.Size);
        else sorted = all.OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase);
        long size = 0;
        double dsum = 0;
        foreach (LibItem it in sorted)
        {
            it.Cover = CoverFor(it.Id);
            lbLib.Items.Add(it);
            size += it.Size;
            dsum += it.DurSec;
        }
        tbLibStats.Text = lbLib.Items.Count + " szám · " + Bytes(size) + (dsum > 0 ? " · " + Hm(dsum) : "");
        if (total == 0)
        {
            if (playerMode)
                tbLibEmpty.Text = folders.Count == 0
                    ? "Még nincs zenemappa.\nAdj hozzá egyet a Beállításokban."
                    : "A kiválasztott mappákban nem található zene.";
            else
                tbLibEmpty.Text = "A könyvtár üres.\nTölts le számokat a Keresés oldalon, vagy húzz ide hangfájlokat.";
        }
        else tbLibEmpty.Text = "Nincs a szűrőnek megfelelő szám.";
        tbLibEmpty.Visibility = lbLib.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        tbSideCount.Text = total + " szám a könyvtárban";
        SelectNowIn(lbLib, false);
    }

    List<string> LibFiles()
    {
        return lbLib.Items.Cast<LibItem>().Select(i => i.Path).ToList();
    }

    List<string> SelPaths(ListBox lb)
    {
        return lb.Items.Cast<LibItem>().Where(i => lb.SelectedItems.Contains(i)).Select(i => i.Path).ToList();
    }

    void LibPlay()
    {
        if (lbLib.Items.Count == 0) return;
        List<string> sel = SelPaths(lbLib);
        if (sel.Count > 1) PlayQueue(sel, 0);
        else
        {
            int idx = lbLib.SelectedIndex;
            if (idx < 0) idx = 0;
            PlayQueue(LibFiles(), idx);
        }
    }

    void OpenPath(string p)
    {
        try { Process.Start("explorer.exe", "\"" + p + "\""); } catch { }
    }

    void OpenMusicFolder()
    {
        if (!playerMode) { OpenPath(musicDir); return; }
        if (folders.Count > 0) OpenPath(folders[0]);
        else ShowPage(4);
    }

    void ImportFiles(string[] files)
    {
        if (files == null || ovSetup.Visibility == Visibility.Visible) return;
        if (playerMode)
        {
            List<string> toPlay = new List<string>();
            int added = 0;
            foreach (string f in files)
            {
                try
                {
                    if (Directory.Exists(f)) { int before = folders.Count; AddFolder(f); if (folders.Count > before) added++; }
                    else if (File.Exists(f) && IsAudio(f)) toPlay.Add(f);
                }
                catch { }
            }
            if (toPlay.Count > 0) { PlayQueue(toPlay, 0); SetStatus(toPlay.Count + " fájl lejátszása."); }
            else if (added > 0) SetStatus(added + " mappa hozzáadva a könyvtárhoz.");
            return;
        }
        int n = 0;
        foreach (string f in files)
        {
            try
            {
                if (!File.Exists(f) || !IsAudio(f)) continue;
                string dest = Path.Combine(musicDir, Path.GetFileName(f));
                if (File.Exists(dest)) continue;
                File.Copy(f, dest);
                n++;
            }
            catch { }
        }
        RefreshLibrary(true);
        UpdateStorage();
        SetStatus(n + " fájl importálva a könyvtárba.");
    }

    void DeleteSelectedLib()
    {
        List<LibItem> sel = lbLib.SelectedItems.Cast<LibItem>().ToList();
        if (sel.Count == 0) { SetStatus("Jelölj ki egy vagy több számot."); return; }
        string msg = playerMode
            ? "Biztosan VÉGLEGESEN törlöd a kijelölt " + sel.Count + " fájlt a lemezről?"
            : "Biztosan törlöd a kijelölt " + sel.Count + " számot a lemezről?";
        if (MessageBox.Show(win, msg, "Törlés", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        foreach (LibItem it in sel)
        {
            if (curFile != null && string.Equals(curFile, it.Path, StringComparison.OrdinalIgnoreCase))
            {
                mp.Stop(); mp.Close(); isPlaying = false; curFile = null; resumePlay = false;
                SetNow(NoPlay, "", null);
                UpdatePlayButton();
            }
            try { File.Delete(it.Path); } catch (Exception ex) { SetStatus(ex.Message); }
            if (it.Id != "" && !playerMode)
            {
                meta.Remove(it.Id);
                try { File.Delete(Path.Combine(thumbDir, it.Id + ".jpg")); } catch { }
            }
            durs.Remove(it.Path);
            foreach (PlayList pl in lists) RemFrom(pl, it.Path);
            play.RemoveAll(x => SameP(x, it.Path));
            orig.RemoveAll(x => SameP(x, it.Path));
        }
        pos = curFile != null ? play.FindIndex(x => SameP(x, curFile)) : Math.Min(pos, play.Count - 1);
        SaveLists(); SaveMeta();
        RefreshLibrary(true);
        RefreshLists();
        RefreshQueue();
        UpdateNowFav();
        UpdateStorage();
    }

    void HookRows(ListBox lb, Action<string, object> act)
    {
        lb.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
        {
            Button b = e.OriginalSource as Button;
            if (b == null || b.Tag == null) return;
            act(b.Tag.ToString(), b.DataContext);
            e.Handled = true;
        }));
    }

    // =====================================================================
    // kedvencek / listák
    void ToggleFav(string path)
    {
        if (InPl(favList, path)) RemFrom(favList, path); else favList.Files.Add(path);
        SaveLists();
        SyncFav();
        RefreshLists();
    }

    void SyncFav()
    {
        foreach (ListBox lb in new ListBox[] { lbLib, lbListTracks, lbQueue })
            foreach (object o in lb.Items)
            {
                LibItem it = o as LibItem;
                if (it != null) it.Fav = InPl(favList, it.Path);
            }
        UpdateNowFav();
    }

    void UpdateNowFav()
    {
        bool ok = curFile != null && !previewMode;
        btnNowFav.IsEnabled = ok;
        bool fav = ok && InPl(favList, curFile);
        btnNowFav.Content = fav ? "\uEB52" : "\uEB51";
        if (fav) btnNowFav.Foreground = B("#FF5C8A");
        else btnNowFav.SetResourceReference(Control.ForegroundProperty, "SubText");
    }

    int AddFilesToList(PlayList pl, List<string> paths)
    {
        int n = 0;
        foreach (string p in paths)
        {
            if (!InPl(pl, p)) { pl.Files.Add(p); n++; }
        }
        SaveLists();
        RefreshLists();
        SyncFav();
        SetStatus(n + " szám hozzáadva: " + pl.Name);
        return n;
    }

    void RefreshLists()
    {
        lbLists.Items.Clear();
        foreach (PlayList p in lists) lbLists.Items.Add(p);
        if (activePl == null || !lists.Contains(activePl)) activePl = favList;
        lbLists.SelectedItem = activePl;
        RefreshListTracks();
    }

    void RefreshListTracks()
    {
        lbListTracks.Items.Clear();
        if (activePl == null) return;
        double dsum = 0;
        long ssum = 0;
        int n = 0;
        foreach (string p in activePl.Files)
        {
            if (!File.Exists(p)) continue;
            LibItem it = MakeLib(p, true);
            lbListTracks.Items.Add(it);
            dsum += it.DurSec; ssum += it.Size; n++;
        }
        tbListName.Text = (activePl.Special ? "❤  " : "") + activePl.Name;
        tbListStats.Text = n + " szám" + (dsum > 0 ? " · " + Hm(dsum) : "") + " · " + Bytes(ssum);
        tbListEmpty.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectNowIn(lbListTracks, false);
    }

    void DeleteList()
    {
        if (activePl == null) return;
        if (activePl.Special) { SetStatus("A Kedvencek lista nem törölhető."); return; }
        if (MessageBox.Show(win, "Törlöd a(z) „" + activePl.Name + "” listát? (A számok megmaradnak.)", "Lista törlése", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        lists.Remove(activePl);
        activePl = favList;
        SaveLists();
        RefreshLists();
    }

    void PlayActiveList(int idx, bool shuf)
    {
        List<string> files = lbListTracks.Items.Cast<LibItem>().Select(i => i.Path).ToList();
        if (files.Count == 0) { SetStatus("A lista üres."); return; }
        if (shuf)
        {
            shuffle = true;
            btnShuffle.IsChecked = true;
            idx = rnd.Next(files.Count);
        }
        PlayQueue(files, idx);
    }

    void ShowPick(string title, Action<PlayList> cb)
    {
        pickCb = cb;
        ovlMode = 1;
        tbOvlTitle.Text = title;
        lbPick.Items.Clear();
        foreach (PlayList p in lists) lbPick.Items.Add(p);
        lbPick.SelectedIndex = -1;
        lbPick.Visibility = Visibility.Visible;
        tbOvlInput.Tag = "Vagy hozz létre újat – a lista neve...";
        tbOvlInput.Text = "";
        btnOvlOk.Content = "➕  Új lista";
        ovl.Visibility = Visibility.Visible;
    }

    void ShowPrompt(string title, string def, string okText, Action<string> cb)
    {
        textCb = cb;
        ovlMode = 2;
        tbOvlTitle.Text = title;
        lbPick.Visibility = Visibility.Collapsed;
        tbOvlInput.Tag = "Név...";
        tbOvlInput.Text = def;
        btnOvlOk.Content = okText;
        ovl.Visibility = Visibility.Visible;
        win.Dispatcher.BeginInvoke(new Action(() => { tbOvlInput.Focus(); tbOvlInput.SelectAll(); }), DispatcherPriority.Input);
    }

    void HideOvl()
    {
        ovl.Visibility = Visibility.Collapsed;
        ovlMode = 0;
    }

    void OvlOk()
    {
        if (ovlMode == 1)
        {
            string name = tbOvlInput.Text.Trim();
            if (name == "") name = "Új lista " + lists.Count;
            PlayList pl = new PlayList(name);
            lists.Add(pl);
            SaveLists();
            RefreshLists();
            Action<PlayList> cb = pickCb;
            HideOvl();
            if (cb != null) cb(pl);
        }
        else if (ovlMode == 2)
        {
            string t = tbOvlInput.Text.Trim();
            Action<string> cb = textCb;
            HideOvl();
            if (cb != null && t != "") cb(t);
        }
    }

    // =====================================================================
    // lejátszási sor
    List<string> Shuffled(List<string> src)
    {
        List<string> l = new List<string>(src);
        for (int i = l.Count - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            string tmp = l[i]; l[i] = l[j]; l[j] = tmp;
        }
        return l;
    }

    void PlayQueue(List<string> files, int idx)
    {
        if (files.Count == 0) return;
        if (idx < 0 || idx >= files.Count) idx = 0;
        orig = new List<string>(files);
        string cur = files[idx];
        if (shuffle)
        {
            play = Shuffled(orig);
            play.Remove(cur);
            play.Insert(0, cur);
        }
        else play = new List<string>(orig);
        pos = play.IndexOf(cur);
        RefreshQueue();
        PlayPos(pos);
    }

    void ApplyShuffle()
    {
        string cur = (pos >= 0 && pos < play.Count) ? play[pos] : null;
        if (shuffle)
        {
            play = Shuffled(orig);
            if (cur != null) { play.Remove(cur); play.Insert(0, cur); pos = 0; }
            else pos = -1;
        }
        else
        {
            play = new List<string>(orig);
            pos = cur != null ? play.IndexOf(cur) : -1;
        }
        RefreshQueue();
        SaveSession();
    }

    void PlayNext(List<string> paths)
    {
        if (paths.Count == 0) { SetStatus("Jelölj ki egy vagy több számot."); return; }
        if (play.Count == 0) { PlayQueue(paths, 0); return; }
        string cur = (pos >= 0 && pos < play.Count) ? play[pos] : null;
        List<string> add = paths.Where(p => p != cur).Distinct().ToList();
        foreach (string p in add) { play.Remove(p); orig.Remove(p); }
        pos = cur != null ? play.IndexOf(cur) : -1;
        play.InsertRange(pos + 1, add);
        int oi = cur != null ? orig.IndexOf(cur) + 1 : 0;
        orig.InsertRange(oi, add);
        RefreshQueue();
        SaveSession();
        SetStatus(add.Count + " szám következőnek beállítva.");
    }

    void AddToQueue(List<string> paths)
    {
        if (paths.Count == 0) { SetStatus("Jelölj ki egy vagy több számot."); return; }
        if (play.Count == 0) { PlayQueue(paths, 0); return; }
        List<string> add = paths.Where(p => !play.Contains(p)).Distinct().ToList();
        play.AddRange(add);
        orig.AddRange(add);
        RefreshQueue();
        SaveSession();
        SetStatus(add.Count + " szám a sorhoz adva.");
    }

    void RemoveFromQueue(string path)
    {
        if (curFile != null && string.Equals(curFile, path, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("Az éppen játszó szám nem távolítható el a sorból.");
            return;
        }
        play.Remove(path);
        orig.Remove(path);
        pos = curFile != null ? play.IndexOf(curFile) : Math.Min(pos, play.Count - 1);
        RefreshQueue();
        SaveSession();
    }

    void ClearQueue()
    {
        string cur = curFile;
        play = new List<string>();
        orig = new List<string>();
        if (cur != null && !previewMode) { play.Add(cur); orig.Add(cur); pos = 0; } else pos = -1;
        RefreshQueue();
        SaveSession();
        SetStatus("Sor kiürítve.");
    }

    void RefreshQueue()
    {
        lbQueue.Items.Clear();
        foreach (string f in play) lbQueue.Items.Add(MakeLib(f, true));
        int left = (pos >= 0) ? play.Count - pos - 1 : play.Count;
        tbQueueStats.Text = play.Count + " szám a sorban" + (play.Count > 0 && pos >= 0 ? " · hátra van még " + left : "");
        tbQueueEmpty.Visibility = play.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MarkNow();
        SelectNowIn(lbQueue, false);
    }

    void MarkNow()
    {
        foreach (ListBox lb in new ListBox[] { lbLib, lbListTracks, lbQueue })
            foreach (object o in lb.Items)
            {
                LibItem it = o as LibItem;
                if (it != null)
                    it.Now = !previewMode && curFile != null && string.Equals(it.Path, curFile, StringComparison.OrdinalIgnoreCase);
            }
    }

    // =====================================================================
    // lejátszó
    void SetNow(string title, string artist, Brush cover)
    {
        tbNow.Text = title;
        tbNowArtist.Text = artist ?? "";
        bdCover.Background = cover;
        // az ablak címe (és így a tálca-előnézet fejléce) a szám címe és előadója
        if (string.IsNullOrEmpty(title) || title == NoPlay) win.Title = AppTitle;
        else win.Title = string.IsNullOrEmpty(artist) ? title : title + " - " + artist;
    }

    void PlayPos(int p)
    {
        if (p < 0 || p >= play.Count) return;
        pos = p;
        string f = play[p];
        if (!File.Exists(f)) { SetStatus("Hiányzó fájl: " + Path.GetFileName(f)); return; }
        previewMode = false;
        curFile = f;
        resumeSeek = 0;
        resumePlay = false;
        mp.Open(new Uri(f));
        mp.Play();
        isPlaying = true;
        LibItem it = MakeLib(f, true);
        SetNow(it.Title, it.Artist, it.Cover);
        SetStatus("Lejátszás.");
        UpdatePlayButton();
        UpdateNowFav();
        MarkNow();
        SelectNow(true);
        SaveSession();
    }

    void Next(bool auto)
    {
        if (play.Count == 0) return;
        if (repeat == 2 && auto && curFile != null) { PlayPos(pos); return; }
        int n = pos + 1;
        if (n >= play.Count)
        {
            if (repeat == 1 || !auto)
            {
                if (shuffle) { play = Shuffled(orig); RefreshQueue(); }
                n = 0;
            }
            else
            {
                mp.Stop();
                isPlaying = false;
                UpdatePlayButton();
                SaveSession();
                return;
            }
        }
        PlayPos(n);
    }

    void Prev()
    {
        if (play.Count == 0) return;
        if (mp.Position.TotalSeconds > 3 && !previewMode) { mp.Position = TimeSpan.Zero; return; }
        int n = pos - 1;
        if (n < 0) n = play.Count - 1;
        PlayPos(n);
    }

    void TogglePlay()
    {
        resumePlay = false;
        if (isPlaying)
        {
            mp.Pause();
            isPlaying = false;
        }
        else
        {
            if (previewMode)
            {
                if (mp.Position.TotalSeconds >= 20) mp.Position = TimeSpan.Zero;
                mp.Play();
                isPlaying = true;
            }
            else if (curFile == null)
            {
                if (play.Count > 0) { PlayPos(pos < 0 ? 0 : pos); return; }
                List<string> all = LibFiles();
                if (all.Count == 0) { SetStatus("A könyvtár üres."); return; }
                PlayQueue(all, 0);
                return;
            }
            else
            {
                mp.Play();
                isPlaying = true;
            }
        }
        UpdatePlayButton();
        SaveSession();
    }

    void UpdatePlayButton()
    {
        btnPlay.Content = isPlaying ? "\uE769" : "\uE768";
        if (thumbPlay != null)
        {
            thumbPlay.ImageSource = isPlaying ? imgPause : imgPlay;
            thumbPlay.Description = isPlaying ? "Szünet" : "Lejátszás";
        }
    }

    void UpdateRepeatButton()
    {
        btnRepeat.Content = repeat == 2 ? "\uE8ED" : "\uE8EE";
        if (repeat == 0) btnRepeat.SetResourceReference(Control.ForegroundProperty, "SubText");
        else btnRepeat.SetResourceReference(Control.ForegroundProperty, "Accent");
        btnRepeat.ToolTip = repeat == 0 ? "Ismétlés: ki" : (repeat == 1 ? "Ismétlés: összes" : "Ismétlés: egy szám");
    }

    // A csúszka 0..1 értékéből köbös görbével, a MaxGain-nel skálázva lesz a tényleges hangerő.
    static double Gain(double v)
    {
        if (v <= 0.001) return 0;
        return MaxGain * Math.Pow(v, 3);
    }

    void ApplyVolume()
    {
        mp.Volume = muted ? 0 : Gain(vol);
        btnMute.Content = (muted || vol <= 0.001) ? "\uE74F" : "\uE767";
        tbVol.Text = (int)Math.Round(vol * 100) + "%";
    }

    void UpdateSleepButton()
    {
        string t;
        if (sleepAt == DateTime.MinValue) t = "😴 ki";
        else
        {
            int m = (int)Math.Ceiling((sleepAt - DateTime.Now).TotalMinutes);
            t = "😴 " + Math.Max(m, 0) + " p";
        }
        if ((string)btnSleep.Content != t) btnSleep.Content = t;
    }

    static string Fmt(double s)
    {
        if (double.IsNaN(s) || s < 0) s = 0;
        TimeSpan t = TimeSpan.FromSeconds(s);
        return ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00");
    }

    static string Hm(double s)
    {
        int m = (int)Math.Round(s / 60.0);
        if (m < 60) return m + " perc";
        return (m / 60) + " ó " + (m % 60) + " p";
    }

    static string Bytes(long b)
    {
        if (b < 1024) return b + " B";
        double k = b / 1024.0;
        if (k < 1024) return k.ToString("0") + " KB";
        double m = k / 1024.0;
        if (m < 1024) return m.ToString("0.0") + " MB";
        return (m / 1024.0).ToString("0.00") + " GB";
    }

    void Tick()
    {
        double total = 0;
        if (previewMode) total = 20;
        else if (mp.NaturalDuration.HasTimeSpan) total = mp.NaturalDuration.TimeSpan.TotalSeconds;
        double cur = mp.Position.TotalSeconds;
        if (!seeking)
        {
            updating = true;
            sdSeek.Maximum = total > 0 ? total : 1;
            sdSeek.Value = Math.Min(cur, sdSeek.Maximum);
            updating = false;
            tbPos.Text = Fmt(cur);
        }
        tbDur.Text = Fmt(total);
        if (previewMode && isPlaying && cur >= 20)
        {
            mp.Pause();
            isPlaying = false;
            UpdatePlayButton();
            SetStatus("Az előnézet véget ért (20 mp).");
        }
        if (sleepAt != DateTime.MinValue)
        {
            if (DateTime.Now >= sleepAt)
            {
                sleepAt = DateTime.MinValue;
                sleepIdx = 0;
                if (isPlaying) { mp.Pause(); isPlaying = false; UpdatePlayButton(); SaveSession(); }
                SetStatus("Alvásidőzítő: a lejátszás leállt.");
            }
            UpdateSleepButton();
        }
        if (++saveTick >= 20)
        {
            saveTick = 0;
            if (isPlaying) SaveSession();
        }
    }

    // =====================================================================
    // tárhely
    static long DirSize(string d)
    {
        long s = 0;
        try
        {
            foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
            {
                try { s += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return s;
    }

    static long FileSize(string f)
    {
        try { return File.Exists(f) ? new FileInfo(f).Length : 0; } catch { return 0; }
    }

    void UpdateStorage()
    {
        if (!win.Dispatcher.CheckAccess())
        {
            win.Dispatcher.BeginInvoke(new Action(UpdateStorage));
            return;
        }
        bool pm = playerMode;
        string[] lp = libPaths.ToArray();
        Task.Run(() =>
        {
            long yt = FileSize(ytdlp);
            long exe = FileSize(exePath);
            long data = DirSize(dataDir);
            if (pm)
            {
                long music = 0;
                foreach (string f in lp) music += FileSize(f);
                return new long[] { music, data, exe };
            }
            long m2 = DirSize(musicDir);
            long thumbs = DirSize(thumbDir);
            long cache = DirSize(cacheDir);
            long other = Math.Max(0, data - thumbs - cache - yt);
            return new long[] { m2, thumbs, cache, yt, exe, other };
        }).ContinueWith(t =>
        {
            if (t.IsFaulted) return;
            long[] v = t.Result;
            win.Dispatcher.BeginInvoke(new Action(() => RenderStorage(v, pm)));
        });
    }

    void RenderStorage(long[] v, bool pm)
    {
        long sum = 0;
        foreach (long x in v) sum += x;
        tbSideStore.Text = pm ? Bytes(v[0]) : Bytes(sum);

        spStore.Children.Clear();
        TextBlock big = new TextBlock();
        big.Text = Bytes(sum);
        big.FontSize = 26;
        big.FontWeight = FontWeights.SemiBold;
        spStore.Children.Add(big);

        TextBlock sub = new TextBlock();
        sub.Text = pm
            ? "a zenék a megadott mappákban, valamint a program adatai és az exe"
            : "a program összes tárhelyhasználata (zenék, yt-dlp, adatok és maga az exe)";
        sub.FontSize = 12;
        sub.TextWrapping = TextWrapping.Wrap;
        sub.Margin = new Thickness(0, 0, 0, 12);
        sub.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
        spStore.Children.Add(sub);

        string a0 = dark ? AccDark[accent] : AccLight[accent];
        string[] names = pm
            ? new string[] { "Zenék (a mappákban)", "Program adatai", "Program (exe)" }
            : new string[] { "Zenék", "Borítók", "Előnézetek (ideiglenes)", "yt-dlp", "Program (exe)", "Egyéb adatok" };
        string[] cols = pm
            ? new string[] { a0, "#B07CFF", "#FF7AB6" }
            : new string[] { a0, "#B07CFF", "#33D6C0", "#FFB65C", "#FF7AB6", "#8E94A6" };

        Grid bar = new Grid();
        bar.Height = 14;
        bar.Margin = new Thickness(0, 0, 0, 12);
        for (int i = 0; i < v.Length; i++)
        {
            ColumnDefinition cd = new ColumnDefinition();
            cd.Width = new GridLength(Math.Max(v[i], 1), GridUnitType.Star);
            bar.ColumnDefinitions.Add(cd);
            Border seg = new Border();
            seg.CornerRadius = new CornerRadius(5);
            seg.Margin = new Thickness(0, 0, i < v.Length - 1 ? 2 : 0, 0);
            seg.Background = B(cols[i]);
            seg.ToolTip = names[i] + ": " + Bytes(v[i]);
            Grid.SetColumn(seg, i);
            bar.Children.Add(seg);
        }
        spStore.Children.Add(bar);

        for (int i = 0; i < v.Length; i++)
        {
            Grid row = new Grid();
            row.Margin = new Thickness(0, 3, 0, 3);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Ellipse dot = new Ellipse();
            dot.Width = 10; dot.Height = 10;
            dot.Fill = B(cols[i]);
            dot.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(dot);
            TextBlock n = new TextBlock();
            n.Text = names[i];
            n.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(n, 1);
            row.Children.Add(n);
            TextBlock sz = new TextBlock();
            sz.Text = Bytes(v[i]);
            sz.FontWeight = FontWeights.SemiBold;
            Grid.SetColumn(sz, 2);
            row.Children.Add(sz);
            spStore.Children.Add(row);
        }

        try
        {
            string root = Path.GetPathRoot(baseDir);
            DriveInfo di = new DriveInfo(root);
            TextBlock fr = new TextBlock();
            fr.Text = "Szabad hely a(z) " + root + " meghajtón: " + Bytes(di.AvailableFreeSpace);
            fr.FontSize = 12;
            fr.Margin = new Thickness(0, 10, 0, 0);
            fr.SetResourceReference(TextBlock.ForegroundProperty, "SubText");
            spStore.Children.Add(fr);
        }
        catch { }
    }
}
