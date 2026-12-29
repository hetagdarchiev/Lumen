using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Lumen;

public sealed record ReceiptDraft(string Store,decimal? Amount,DateTime? Date);
public sealed record ReceiptWord(string Text,double X,double CenterY,double Height);

/// <summary>Extract suggestions only. The caller must display a review form and
/// obtain a separate confirmation before adding a transaction.</summary>
public static partial class Receipt
{
    public static string Align(IEnumerable<ReceiptWord> words)
    {
        var source=words.Where(x=>x.Height>0&&!string.IsNullOrWhiteSpace(x.Text))
            .OrderBy(x=>x.CenterY).Take(10000);
        var result=new StringBuilder();
        var row=new List<ReceiptWord>();
        void Write()
        {
            if(row.Count==0)return;
            result.AppendLine(string.Join(" ",row.OrderBy(w=>w.X).Select(w=>w.Text)));
            row.Clear();
        }
        foreach(var word in source)
        {
            if(row.Count>0&&word.CenterY-row[0].CenterY>.58*Math.Max(word.Height,row[0].Height))Write();
            row.Add(word);
        }
        Write();
        return result.ToString();
    }

    static bool Valid(decimal value)=>value is >=.01m and <=999999999.99m&&decimal.Round(value,2)==value;
    static readonly CultureInfo Culture=CultureInfo.InvariantCulture;

    // Read a printed fiscal QR payload without ever following an embedded URL.
    public static ReceiptDraft? FromQr(string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw)||raw.Length>2048)return null;
        var query=raw.Trim();
        if(query.StartsWith("?"))query=query[1..];
        if(query.Contains("://"))return null;
        var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in query.Split('&'))
        {
            int split=pair.IndexOf('=');
            if(split<1||split>8||!fields.TryAdd(pair[..split],pair[(split+1)..]))return null;
        }
        if(!fields.TryGetValue("s",out var total)||!fields.TryGetValue("t",out var stamp)||
            !fields.TryGetValue("fn",out var serial)||serial.Length is <6 or >30||!serial.All(char.IsAsciiDigit)||
            fields.GetValueOrDefault("n","1")!="1"||
            !decimal.TryParse(total.Replace(',','.'),NumberStyles.AllowDecimalPoint,Culture,out var amount)||!Valid(amount)||
            !DateTime.TryParseExact(stamp,["yyyyMMdd'T'HHmm","yyyyMMdd'T'HHmmss"],Culture,DateTimeStyles.None,out var date)||
            date.Year is <1900 or >=9999)return null;
        return new("",amount,date.Date);
    }

    [GeneratedRegex(@"(?i)(?:^|[^\p{L}])(?:итог(?:о)?|к\s*оплате|сумма\s+чека|grand\s*total|total(?:\s+(?:due|a\s+pagar))?|amount\s+due|a\s+pagar)(?:\b|[0-9])|合计|应付|实付|合計|お支払",RegexOptions.CultureInvariant,150)]
    private static partial Regex TotalLine();

    [GeneratedRegex(@"(?i)сдача|скидк|наличн|подытог|без\s+скид|подитог|промежут|sub\s*total|change|cash|discount|tax|iva\b|descuento|cambio|お釣|小計|小计|找零|优惠|税額|合計点数",RegexOptions.CultureInvariant,150)]
    private static partial Regex IgnoreLine();

    [GeneratedRegex(@"(?<!\d)(?:\d{4}[-./年]\d{1,2}[-./月]\d{1,2}日?|\d{1,2}[-./]\d{1,2}[-./](?:20\d{2}|\d{2}))(?!\d)",RegexOptions.CultureInvariant,150)]
    private static partial Regex DatePattern();

    [GeneratedRegex(@"(?<![\d.,])(?:\d{1,3}(?:[ '.，,]\d{3}){1,2}|\d{1,9})(?:[.,]\d{1,2})?(?![\d.,])",RegexOptions.CultureInvariant,150)]
    private static partial Regex NumberPattern();

    static decimal? Price(string value)
    {
        string number=value.Replace(" ","").Replace("'","").Replace('，',',');
        int last=Math.Max(number.LastIndexOf('.'),number.LastIndexOf(','));
        int decimalPlaces=last<0?0:number.Length-last-1;
        string digits=number.Replace(".","").Replace(",","");
        if(!decimal.TryParse(digits,NumberStyles.None,Culture,out var n))return null;
        decimal amount=n/(decimalPlaces==2?100m:decimalPlaces==1?10m:1m);
        return Valid(amount)?amount:null;
    }

    public static ReceiptDraft ReadText(string? text,string language)
    {
        if(string.IsNullOrWhiteSpace(text))return new("",null,null);
        var lines=text[..Math.Min(text.Length,64000)].Normalize(NormalizationForm.FormKC)
            .Replace('\u00a0',' ').Replace('\u202f',' ').Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Where(s=>s.Length<=480).Take(600).ToArray();
        DateTime? day=null;
        decimal? total=null;
        string merchant="";
        int score=0,after=-1;
        for(int i=0;i<lines.Length;i++)
        {
            var line=lines[i];
            var date=DatePattern().Match(line);
            if(day==null&&date.Success)
            {
                string normalized=date.Value.TrimEnd('日').Replace('年','/').Replace('月','/').Replace('-','/').Replace('.','/');
                var formats=language=="en"?new[]{"yyyy/M/d","M/d/yyyy","M/d/yy","d/M/yyyy","d/M/yy"}:
                    ["yyyy/M/d","d/M/yyyy","d/M/yy","M/d/yyyy","M/d/yy"];
                if(DateTime.TryParseExact(normalized,formats,Culture,DateTimeStyles.None,out var found)&&found.Year is >=1900 and <9999)
                    day=found.Date;
            }
            if(IgnoreLine().IsMatch(line))continue;
            var marker=TotalLine().Match(line);
            if(!marker.Success&&!date.Success&&i<6&&merchant==""&&line.Length is >=2 and <=70&&
               line.Count(char.IsLetter)>=2&&!line.Any(char.IsControl)&&!line.Contains("://")&&line.Count(char.IsDigit)<6)
                merchant=line;
            if(!marker.Success&&i!=after)continue;
            string tail=marker.Success?line[(marker.Index+marker.Length)..]:line;
            if(date.Success)tail=DatePattern().Replace(tail,"");
            var amounts=NumberPattern().Matches(tail);
            if(amounts.Count==0){if(marker.Success)after=i+1;continue;}
            if(Price(amounts[^1].Value) is not {} money)continue;
            int rank=marker.Success?3:2;
            if(marker.Value.Contains("due",StringComparison.OrdinalIgnoreCase)||marker.Value.Contains("оплате",StringComparison.OrdinalIgnoreCase)||
                marker.Value is "实付" or "お支払")rank++;
            if(rank>=score){score=rank;total=money;}
        }
        return new(merchant,total,day);
    }
}
