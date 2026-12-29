using static Lumen.L10n;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Styling;
using System.Text;
using System.Globalization;

namespace Lumen;

public sealed partial class LumenView
{
    IPlatformSettings? platform;
    Bitmap? wallpaper;
    bool simple;
    string order="",hiddenWidgets="5";
    string AppearanceFile=>Path.Combine(dataFolder,"display.bin");
    string CoverFile=>Path.Combine(dataFolder,"cover.bin");
    string LayoutOrder=>order!=""?order:mobile?"012345":"021345";
    bool oled=>prefs.Theme=="oled";
    bool dark=>prefs.Theme=="auto"?platform?.GetColorValues().ThemeVariant!=PlatformThemeVariant.Light:prefs.Theme!="light";
    string card=>oled?"#0D1014":dark?"#152030":"#FCFEFF";
    string line=>oled?"#222A30":dark?"#293A50":"#DCE5EC";
    string field=>oled?"#171A1D":dark?"#1D2D40":"#EDF3F9";
    string back=>oled?"#000000":dark?"#0A111C":"#EAF1F6";
    string accent=>prefs.Accent switch {
        "blue"=>dark?"#80C8FF":"#2365BE","lilac"=>dark?"#C0ABFF":"#7146B7",
        "amber"=>dark?"#FFCC7D":"#89520E","rose"=>dark?"#FF9DB9":"#B32658",
        "jade"=>dark?"#A9E68E":"#367125","sky"=>dark?"#8FE6FF":"#00688E",
        "peach"=>dark?"#FFB191":"#AE4615",
        var hex when hex.StartsWith('#')=>Legible(hex,dark),
        _=>dark?"#61E5CB":"#007566"};
    string contrast=>dark?"#071822":"#FFFFFF";

    static string Mix(string basis,string tone,double ratio)
    {
        Color a=Color.Parse(basis),b=Color.Parse(tone);
        byte Blend(int x,int y)=>(byte)Math.Round(x*(1-ratio)+y*ratio);
        return $"#{Blend(a.R,b.R):X2}{Blend(a.G,b.G):X2}{Blend(a.B,b.B):X2}";
    }

    // Keep foregrounds readable even if a custom accent is nearly black or white.
    static string Legible(string hex,bool dark)
    {
        Color c=Color.Parse(hex);
        static double Linear(byte value)=>value<=10?value/3294.6:Math.Pow((value/255d+0.055)/1.055,2.4);
        double light=.2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);
        if(dark&&light<.38)return Mix(hex,"#FFFFFF",.66);
        if(!dark&&light>.155)return Mix(hex,"#000000",.59);
        return hex;
    }

    static LinearGradientBrush Sheen(string first,string middle,string end)=>new(){
        StartPoint=new(0,0,RelativeUnit.Relative),EndPoint=new(1,1,RelativeUnit.Relative),
        GradientStops={new GradientStop(Color.Parse(first),0),
            new GradientStop(Color.Parse(middle),.53),new GradientStop(Color.Parse(end),1)}};

    IBrush CanvasBrush()=>simple||oled?B(back):
        Sheen(Mix(back,accent,dark?.15:.07),back,Mix(back,dark?"#7590F6":"#94B0FF",dark?.085:.10));

    Border Card(Control c,int? pad=null)
    {
        var container=Box(c,card,mobile?20:22,pad??(mobile?17:23),line);
        if(simple||oled)return container;
        container.Background=Sheen(Mix(card,accent,dark?.068:.035),
            (dark?"#E8":"#EF")+card[1..],(dark?"#D8":"#DF")+card[1..]);
        container.BorderBrush=Sheen(dark?"#506678":"#FFFFFF",line,dark?"#35445C":"#D0DEE9");
        if(!mobile)container.BoxShadow=BoxShadows.Parse(dark?"0 6 19 0 #20020611":"0 6 18 0 #0E274672");
        return container;
    }

    void ThemeChanged(object? sender,PlatformColorValues values)
    {
        if(prefs?.Theme=="auto")Dispatcher.UIThread.Post(()=>{if(!closed)Refresh();});
    }

    byte[] ReadDeviceFile(string path)=>ledger.Vault?.Read(path)??File.ReadAllBytes(path);
    void WriteDeviceFile(string path,byte[] buffer)
    {
        if(ledger.Vault!=null)ledger.Vault.Write(path,buffer);
        else LocalVault.WriteAtomic(path,buffer);
    }

    void LoadAppearance()
    {
        try
        {
            if(File.Exists(AppearanceFile))
            {
                var values=Encoding.ASCII.GetString(ReadDeviceFile(AppearanceFile)).Split('|');
                if(values.Length==3 && (values[0]==""||new string(values[0].Order().ToArray())=="012345") &&
                   values[1].All(ch=>ch is >= '0' and <= '5')&&values[1].Distinct().Count()<6)
                {
                    order=values[0];hiddenWidgets=values[1];simple=values[2]=="1";
                }
            }
        }
        catch(Exception) { /* A damaged layout preference must not prevent recovery of a journal. */ }
        if(File.Exists(CoverFile))LoadWallpaper();
    }

    async void LoadWallpaper()
    {
        try
        {
            var result=await Task.Run(()=>
            {
                using var buffer=new MemoryStream(ReadDeviceFile(CoverFile));
                return new Bitmap(buffer);
            });
            if(closed||wallpaper!=null||!File.Exists(CoverFile)){result.Dispose();return;}
            wallpaper=result;
            Refresh();
        }
        catch(Exception) { if(!closed)Alert(Tr("Не удалось прочитать изображение.")); }
    }

    void SetLayout(string sequence,string hidden,bool reduced)
    {
        WriteDeviceFile(AppearanceFile,Encoding.ASCII.GetBytes(sequence+"|"+hidden+"|"+(reduced?1:0)));
        order=sequence;hiddenWidgets=hidden;simple=reduced;Refresh();
    }

    void DashboardEditor()
    {
        string[] labels=[Tr("Общий баланс"),Tr("Динамика"),Tr("Подписки"),Tr("Задачи"),Tr("Последние операции"),Tr("До зарплаты")];
        var list=Col(7);
        void ChangeLayout(string next,string hidden)
        {
            if(hidden.Distinct().Count()>=6){Alert(Tr("Оставьте хотя бы одну карточку."));return;}
            SetLayout(next,hidden,simple);
            DashboardEditor();
        }
        void Move(int from,int to)
        {
            if(to==from||to is <0 or >5)return;
            string current=LayoutOrder;
            ChangeLayout(current.Remove(from,1).Insert(to,current[from].ToString()),hiddenWidgets);
        }
        var sequence=LayoutOrder;
        for(int i=0;i<sequence.Length;i++)
        {
            int index=i;
            char key=sequence[index];
            bool hidden=hiddenWidgets.Contains(key);
            var grab=Box(Center(Glyph("Menu",muted,17)),field,10);grab.Width=30;grab.Height=39;
            var up=IconBtn("ArrowUp",()=>Move(index,index-1),Tr("Выше"),size:32);up.IsEnabled=index!=0;
            var down=IconBtn("ArrowDown",()=>Move(index,index+1),Tr("Ниже"),size:32);down.IsEnabled=index!=5;
            var show=IconBtn(hidden?"EyeOff":"Eye",()=>ChangeLayout(sequence,hidden?
                hiddenWidgets.Replace(key.ToString(),""):hiddenWidgets+key),hidden?Tr("Показать"):Tr("Скрыть"),null,hidden?muted:accent,36);
            var line=Across("Auto,9,*,Auto",grab,Gap(),T(labels[key-'0'],14,hidden?muted:ink,520,true),Row(1,up,down,show));
            line.Height=49;
            int destination=index;
            bool dragging=false;
            grab.PointerPressed+=(_,e)=>{dragging=true;e.Pointer.Capture(grab);line.Opacity=.7;e.Handled=true;};
            grab.PointerMoved+=(_,e)=>
            {
                if(!dragging)return;
                destination=Math.Clamp((int)(e.GetPosition(list).Y/56),0,5);
                for(int n=0;n<list.Children.Count;n++)((Grid)list.Children[n]).Background=n==destination?B(smallBg):Brushes.Transparent;
                e.Handled=true;
            };
            grab.PointerReleased+=(_,e)=>
            {
                if(!dragging)return;
                dragging=false;
                e.Pointer.Capture(null);line.Opacity=1;
                foreach(Grid row in list.Children)row.Background=Brushes.Transparent;
                try{Move(index,destination);}catch{Alert(Tr("Не удалось сохранить настройки."));}
                e.Handled=true;
            };
            grab.PointerCaptureLost+=(_,_)=>{dragging=false;line.Opacity=1;};
            list.Children.Add(line);
        }
        Modal(Tr("Главный экран"),Col(11,T(Tr("Перетащите карточки за ручку или используйте стрелки. Нажмите на глаз, чтобы скрыть карточку."),13,muted,450,true),
            list,Rule(),Soft(Tr("Вернуть исходный вид"),()=>ChangeLayout("","5")),Primary(Tr("Готово"),HideModal,"Check")));
    }

    async void PickWallpaper()
    {
        try
        {
            var file=await PickPhoto(Tr("Выбрать обложку"));
            if(file==null||closed)return;
            var image=await Task.Run(()=>DevicePhotos.Optimize(file,1800,true));
            if(closed)return;
            using var stream=new MemoryStream(image);
            var preview=new Bitmap(stream);
            WriteDeviceFile(CoverFile,image);
            var old=wallpaper;
            wallpaper=preview;
            if(!prefs.Wallpaper)Change(p=>p.Wallpaper=true);else Refresh();
            old?.Dispose();HideModal();Alert(Tr("Настройки сохранены"));
        }
        catch(Exception){Alert(Tr("Не удалось прочитать изображение."));}
    }

    void ColorEditor()
    {
        var hex=Input(prefs.Accent.StartsWith('#')?prefs.Accent:accent,"#61E5CB",7);
        var preview=Box(Gap(),accent,13);preview.Height=32;
        bool Valid()=>hex.Text is {Length:7} value&&value[0]=='#'&&value.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEFabcdef")<0;
        hex.TextChanged+=(_,_)=>{if(Valid())preview.Background=B(Legible(hex.Text!,dark));};
        Modal(Tr("Свой цвет"),Col(14,Field(Tr("Код цвета HEX"),hex),preview,
            T(Tr("Для читаемости оттенок адаптируется к теме."),13,muted,420,true),
            Primary(Tr("Сохранить"),()=>{
                if(!Valid()){Alert(Tr("Укажите цвет в формате #RRGGBB."));return;}
                Change(p=>p.Accent=hex.Text!.ToUpperInvariant());HideModal();
            },"Check")));
    }

    Control AppearanceOptions(ComboBox language,Func<string,bool,Action<Profile,bool>,Control> toggle)
    {
        string[] modes=["auto","dark","light","oled"];
        var themes=Select([Tr("Как в системе"),Tr("Тёмная"),Tr("Светлая"),"AMOLED"],Array.IndexOf(modes,prefs.Theme));
        themes.SelectionChanged+=(_,_)=>{if(themes.SelectedIndex>=0)Change(p=>p.Theme=modes[themes.SelectedIndex]);};
        var dots=new WrapPanel{Orientation=Orientation.Horizontal};
        foreach(var x in new[]{("mint","#65E3C9"),("blue","#80C8FF"),("lilac","#BEA7FF"),("amber","#FFCC7D"),
            ("rose","#FF9DB9"),("jade","#A9E68E"),("sky","#8FE6FF"),("peach","#FFB191")})
        {
            var b=Tap(prefs.Accent==x.Item1?Center(Glyph("Check","#0D2A2A",18)):Gap(),()=>Change(p=>p.Accent=x.Item1),x.Item2,30,0,16,Tr("Акцент")+" "+x.Item2);
            b.Width=30;b.Margin=new(0,2,6,2);dots.Children.Add(b);
        }
        var reduce=new ToggleSwitch{IsChecked=simple,OffContent="",OnContent="",Width=54,MinWidth=0,VerticalAlignment=V.Center};
        reduce.IsCheckedChanged+=(_,_)=>{try{SetLayout(order,hiddenWidgets,reduce.IsChecked==true);}catch{Alert(Tr("Не удалось сохранить настройки."));}};
        var preview=Box(Gap(),field,13);preview.Height=92;
        if(prefs.Wallpaper)preview.Background=new ImageBrush(wallpaper??Photo){Stretch=Stretch.UniformToFill};
        var panel=Col(12,Heading(Tr("Оформление")),Field(Tr("Язык приложения"),language),
            T(Tr("Только на этом устройстве"),12,muted,450,true),Rule(),
            Field(Tr("Тема"),themes),Across("*,Auto",T(Tr("Акцент")),Link(Tr("Свой цвет"),ColorEditor)),dots,Rule(),
            toggle(Tr("Обложка"),prefs.Wallpaper,(p,v)=>p.Wallpaper=v),
            preview,Soft(Tr("Выбрать обложку"),PickWallpaper));
        if(wallpaper!=null)panel.Children.Add(Link(Tr("Вернуть исходный вид"),()=>
        {
            File.Delete(CoverFile);
            var old=wallpaper;wallpaper=null;Refresh();old?.Dispose();
        }));
        panel.Children.Add(Rule());
        panel.Children.Add(MenuItem("LayoutGrid",Tr("Главный экран"),Tr("Порядок и видимость карточек"),DashboardEditor));
        panel.Children.Add(toggle(Tr("Компактные списки"),prefs.Compact,(p,v)=>p.Compact=v));
        panel.Children.Add(toggle(Tr("Скрыть суммы"),prefs.Privacy,(p,v)=>p.Privacy=v));
        panel.Children.Add(Across("*,Auto",T(Tr("Меньше эффектов"),14.5,ink,490,true),reduce));
        return Card(panel);
    }

    async void Reveal(Control section)
    {
        if(simple||Application.Current?.ApplicationLifetime==null)return;
        var animation=new Animation
        {
            Duration=TimeSpan.FromMilliseconds(165),Easing=new CubicEaseOut(),
            Children={
                new KeyFrame{Cue=new Cue(0),Setters={new Setter(OpacityProperty,.6)}},
                new KeyFrame{Cue=new Cue(1),Setters={new Setter(OpacityProperty,1d)}}
            }
        };
        try{await animation.RunAsync(section);}
        catch(OperationCanceledException){ }
    }
}
