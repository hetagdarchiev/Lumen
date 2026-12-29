namespace Lumen;

internal enum QrKind { Local, FamilyLocal, Cloud, FamilyCloud }

// Keep the credential separate from the endpoint shown to the user. This
// preview does not open a socket, resolve a hostname or write pairing state.
internal sealed class QrInvitation(QrKind kind,string destination,string code)
{
    internal QrKind Kind { get; }=kind;
    internal string Destination { get; }=destination;
    internal string Code { get; }=code;
    internal bool Family=>Kind is QrKind.FamilyLocal or QrKind.FamilyCloud;
    internal bool Online=>Kind is QrKind.Cloud or QrKind.FamilyCloud;

    internal static QrInvitation? Read(string? raw)
    {
        if(raw is not {Length:>0 and <=440}||raw.Any(c=>char.IsControl(c)||
            char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))return null;
        string text=raw.Trim();
        if(text.Length==0)return null;
        try
        {
            if(text.StartsWith("L2 ",StringComparison.Ordinal)||text.StartsWith("F2 ",StringComparison.Ordinal))
            {
                bool shared=text[0]=='F';
                string server=shared ? LanSync.ParseFamilyRelay(text,false).Relay!.Server :
                    CloudSync.ParseInvitation(text,false).Relay.Server;
                var address=new Uri(server);
                if(address.IsLoopback || address.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
                    return null;
                // Display the actual network name, including a non-default port.
                string host=address.IdnHost;
                if(address.HostNameType==UriHostNameType.IPv6)host="["+host+"]";
                string display="https://"+host+(address.IsDefaultPort?"":":"+address.Port);
                return new(shared?QrKind.FamilyCloud:QrKind.Cloud,display,text);
            }
            bool family=text.StartsWith("F1 ",StringComparison.Ordinal);
            var lan=LanSync.ParseLocal(text,family,false);
            string endpoint=lan.Host+":"+lan.Port;
            // Do not accept abbreviated, octal or hexadecimal forms of an IPv4 address.
            if(!text.StartsWith((family?"F1 ":"")+endpoint+" ",StringComparison.Ordinal))return null;
            return new(family?QrKind.FamilyLocal:QrKind.Local,endpoint,text);
        }
        catch(Exception e) when(e is InvalidDataException or InvalidOperationException or FormatException or ArgumentException)
        {return null;}
    }
}
