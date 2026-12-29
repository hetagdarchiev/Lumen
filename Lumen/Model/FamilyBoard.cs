using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Lumen;

public sealed record FamilyItem(string Owner, string OwnerName, string Currency, Entry Value, string Revision);

/// <summary>
/// One family, one authenticated seat per peer. The organiser also persists the
/// explicitly shared household book. Subscription offers from other members
/// remain transient and are never added to the personal ledger.
/// </summary>
public sealed partial class FamilyBoard
{
    const string Host = "host", Self = "self", Organiser = "Организатор";
    const string Unavailable = "Подписка больше недоступна.";
    const string Conflict = "Не удалось изменить подписку. Откройте её заново.";
    const string Disconnected = "Изменение не отправлено. Проверьте подключение.";
    const string Invalid = "Неверные данные семейного доступа.";
    const string Full = "Слишком много общих подписок.";
    // Bound work before processing an untrusted frame. Each connection is independent.
    const int MaxFrame = 4_000_000, MaxRows = 4096, MaxRequests = 64;
    readonly object gate = new();
    readonly Ledger ledger;
    readonly bool host;
    readonly string file;
    Dictionary<string, string> approvals;
    readonly Dictionary<string, Link> links = new();
    Dictionary<string, Local> local = new();
    string? cachedLedger;

    public event Action? Changed;
    public event Action<string>? Error;

    // Include forwarded edits and replies until the sender acknowledges them.
    // Idle catalogue polling alone never qualifies for extra execution time.
    public bool HasPendingTransfers
    {
        get
        {
            lock (gate)
                return outgoing!=null||links.Values.Any(link => link.Connected &&
                    (link.Pending.Count != 0 || link.Results.Count != 0 || link.LastChange!=null));
        }
    }

    // Deliberately separate from Entry. No private fields can flow through the wire codec.
    sealed record Fields(string Name, decimal Amount, string Date, string Period, bool Active)
    {
        public static Fields From(Entry e) => new(e.Name, e.Amount, e.Date, e.Period, e.Active);
        public Entry AsEntry(string id)
        {
            var entry = new Entry { Id = id, Kind = "subs", Name = Name, Amount = Amount,
                Date = Date, Period = Period, Active = Active };
            entry.Validate();
            return entry;
        }
    }

    sealed record Row(string Owner, string Label, string Currency, string Key, string Revision, Fields Data)
    {
        public FamilyItem View() => new(Owner, Label, Currency, Data.AsEntry(Key), Revision);
    }
    sealed record Local(Entry Original, Row Offer);
    sealed record Request(string Id, string Target, string Key, string Revision, Fields Data);
    sealed record Outgoing(Request Edit, string? Origin, string? OriginalId);
    sealed record Frame(string Session, string Seen, List<Row> Rows, List<Request> Edits, Dictionary<string,bool> Results)
    {
        public bool Modern;
        public HomeChange? Command;
        public HomeReply? Reply;
    }

    sealed class Link(string label)
    {
        public string Name = label;
        public bool Connected;
        public readonly string Session = SessionToken();
        public HomeChange? LastChange;
        public bool Accepted;
        public string Remote = "";
        public List<Row> Rows = [];
        public HashSet<(string, string, string)> Offered = [];
        public readonly Dictionary<string, Outgoing> Pending = new();
        public readonly Dictionary<string, Request> Received = new();
        public readonly Dictionary<string, bool> Results = new();
    }

    public FamilyBoard(Ledger ledger, string folder, bool host)
    {
        this.ledger = ledger;
        this.host = host;
        Directory.CreateDirectory(folder);
        file = Path.Combine(folder, "family-shares.json");
        houseFile = Path.Combine(folder,"household.json");
        approvals = ReadApprovals();
        if(host){seat=Host;home=LoadHome();}
    }

    static string Token() => Guid.NewGuid().ToString("N");
    static bool IsToken(string? id) => id?.Length == 32 && Guid.TryParseExact(id, "N", out _);
    static InvalidDataException Bad() => new(Invalid);

    Dictionary<string, string> ReadApprovals()
    {
        var result = new Dictionary<string, string>();
        if (!File.Exists(file)) return result;
        if (new FileInfo(file).Length > MaxFrame) throw Bad();
        using var doc = JsonDocument.Parse(ledger.Vault?.Read(file) ?? File.ReadAllBytes(file));
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw Bad();
        var seen = new HashSet<string>();
        foreach (var pair in doc.RootElement.EnumerateObject())
        {
            var key = pair.Value.ValueKind == JsonValueKind.String ? pair.Value.GetString() : null;
            if (result.Count >= MaxRows || !Entry.ValidId(pair.Name) || Book.IsExample(pair.Name) ||
                key == pair.Name || !IsToken(key) || !seen.Add(key!) || !result.TryAdd(pair.Name, key!)) throw Bad();
        }
        return result;
    }

    void CommitApprovals(Dictionary<string, string> next)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var pair in next) writer.WriteString(pair.Key, pair.Value);
            writer.WriteEndObject();
        }
        if(ledger.Vault==null)LocalVault.WriteAtomic(file,stream.ToArray());
        else ledger.Vault.Write(file,stream.ToArray());
        approvals = next;
        cachedLedger = null;
    }

    // Snapshot identity is a cache invalidation signal only. Never serialize or relay it.
    void RefreshLocal(bool track=true)
    {
        string snapshot = ledger.Snapshot();
        if (ReferenceEquals(snapshot, cachedLedger)) return;
        var next = new Dictionary<string, Local>();
        if (approvals.Count > 0)
        {
            var currency = ledger.Profile.Currency;
            foreach (var original in ledger.Entries)
            {
                if (original.Kind != "subs" || !approvals.TryGetValue(original.Id, out var key)) continue;
                var data = Fields.From(original);
                string rev = local.TryGetValue(key, out var old) && old.Offer.Currency == currency && old.Offer.Data == data
                    ? old.Offer.Revision : Token();
                var row = new Row(host ? Host : Self, host ? Organiser : "", currency, key, rev, data);
                next.Add(key, new Local(original, row));
            }
        }
        var previous=local;
        local = next;
        cachedLedger = snapshot;
        if(host)
        {
            ReconcilePayments(Host,next.Values.Select(x=>x.Offer));
            if(track)
            {
                var edited=next.Values.FirstOrDefault(x=>previous.TryGetValue(x.Offer.Key,out var old)
                    && old.Offer.Revision!=x.Offer.Revision);
                if(edited!=null)RecordSubscription(Host,"edit",edited.Offer.Key);
                var gone=previous.Keys.FirstOrDefault(id=>!next.ContainsKey(id)&&approvals.ContainsValue(id));
                if(gone!=null)RecordSubscription(Host,"hide",gone);
            }
        }
    }

    public bool IsShared(string localId)
    {
        lock (gate)
        {
            RefreshLocal();
            return approvals.TryGetValue(localId, out var key) && local.ContainsKey(key);
        }
    }

    public void Share(string localId, bool visible)
    {
        lock (gate)
        {
            if (visible == approvals.ContainsKey(localId)) return;
            var next = new Dictionary<string, string>(approvals);
            if (visible)
            {
                if (Book.IsExample(localId) || !ledger.Entries.Any(e => e.Id == localId && e.Kind == "subs"))
                    throw new InvalidDataException(Unavailable);
                if (next.Count >= MaxRows) throw new InvalidDataException(Full);
                next.Add(localId, Token());
            }
            else next.Remove(localId);
            string publicId=visible?next[localId]:approvals[localId];
            CommitApprovals(next);
            RefreshLocal();
            if(host)RecordSubscription(Host,visible?"share":"hide",publicId);
        }
        Changed?.Invoke();
    }

    IEnumerable<Row> Visible() => links.Values.Where(x => x.Connected).SelectMany(x => x.Rows);
    public List<FamilyItem> Others
    {
        get
        {
            lock (gate) return Visible().OrderBy(r => r.Data.Date, StringComparer.Ordinal)
                .ThenBy(r => r.Key, StringComparer.Ordinal).Select(r => r.View()).ToList();
        }
    }

    public void Edit(FamilyItem before, Entry newValues)
    {
        lock (gate)
        {
            if(!CanEdit)throw new InvalidDataException(AccessDenied);
            var row = Visible().FirstOrDefault(r => r.Owner == before.Owner && r.Key == before.Value.Id);
            if (row == null) throw new InvalidDataException(Unavailable);
            if (row.Revision != before.Revision || row.Currency != before.Currency)
                throw new InvalidDataException(Conflict);
            var data = Fields.From(newValues);
            data.AsEntry(row.Key);
            if (row.Data == data) return;
            var link = links[host ? row.Owner : Host];
            string target = host ? Self : row.Owner;
            if (link.Pending.Count >= MaxRequests ||
                link.Pending.Values.Any(p => p.Edit.Key == row.Key && p.Edit.Target == target && p.Origin == null))
                throw new InvalidDataException(Conflict);
            var edit = new Request(Token(), target, row.Key, row.Revision, data);
            link.Pending.Add(edit.Id, new Outgoing(edit, null, null));
        }
    }

    // A seat is registered before its first authenticated exchange. Rows received
    // during that exchange remain invisible until the transport confirms success.
    public void Peer(string peer, string name, bool connected, bool editable=true)
    {
        bool changed, failed = false;
        lock (gate)
        {
            if (host ? !IsToken(peer) || !ValidLabel(name) : peer != Host) throw Bad();
            if(connected&&host)AdmitPerson(peer,name,editable);
            if(!connected&&!host)
            {
                failed=outgoing!=null;
                DisconnectHome();
            }
            if (!links.TryGetValue(peer, out var link))
            {
                links.Add(peer, new Link(name) { Connected = connected });
                changed = connected;
            }
            else if (!connected)
            {
                changed = link.Connected;
                foreach (var pending in link.Pending.Values)
                    failed |= Finish(pending, false);
                foreach (var other in links.Values)
                    CancelForwarding(other, peer, null);
                // Discard both offers and authorisations. Old frames cannot write
                // after a disconnect because a new session challenge is required.
                links[peer] = new Link(name);
            }
            else
            {
                changed = !link.Connected || link.Name != name;
                if (host && name != link.Name)
                    link.Rows = link.Rows.Select(r => r with { Label = name }).ToList();
                link.Name = name;
                link.Connected = true;
                if(host&&link.Remote.Length!=0)ReconcilePayments(peer,link.Rows);
            }
        }
        if (changed) Changed?.Invoke();
        if (failed) Error?.Invoke(Disconnected);
    }

    static void CancelForwarding(Link destination, string origin, string? id)
    {
        foreach (var (key, pending) in destination.Pending.ToArray())
            if (pending.Origin == origin && (id == null || pending.OriginalId == id))
                destination.Pending.Remove(key);
    }

    bool Finish(Outgoing pending, bool ok)
    {
        if (pending.Origin == null) return !ok;
        var source = links[pending.Origin];
        if (source.Connected && source.Received.ContainsKey(pending.OriginalId!))
            source.Results[pending.OriginalId!] = ok;
        return false;
    }

    Link Registered(string peer) => links.TryGetValue(peer, out var link) ? link : throw Bad();

    public string Send(string peer)
    {
        lock (gate)
        {
            Link link = Registered(peer);
            RefreshLocal();
            IEnumerable<Row> rows = local.Values.Select(x => x.Offer);
            if (host) rows = rows.Concat(Visible().Where(r => r.Owner != peer));
            var frame = new Frame(link.Session, link.Remote,
                rows.OrderBy(r => r.Owner, StringComparer.Ordinal).ThenBy(r => r.Key, StringComparer.Ordinal).ToList(),
                link.Pending.Values.Select(p => p.Edit).ToList(), link.Results);
            if(link.Connected&&SupportsHome(link.Remote))
            {
                frame.Modern=true;
                if(host)frame.Reply=new HomeReply(peer,ForFamily(peer),link.LastChange?.Id??"",link.Accepted);
                else frame.Command=outgoing;
            }
            string result = Write(frame);
            link.Offered = frame.Rows.Select(r => (r.Owner, r.Key, r.Revision)).ToHashSet();
            return result;
        }
    }

    public void Receive(string peer, string json)
    {
        bool changed = false, failed = false, homeFailure=false;
        lock (gate)
        {
            Link link = Registered(peer);
            // Reject invalid fields, duplicate keys and mismatched channels before applying anything.
            var frame = Read(json, peer, link.Name);
            if (frame.Seen.Length > 0 && frame.Seen != link.Session ||
                link.Remote.Length > 0 && frame.Session != link.Remote && link.Connected ||
                (!link.Connected || frame.Seen != link.Session) && (frame.Edits.Count > 0 || frame.Results.Count > 0 || frame.Modern))
                throw Bad();
            if(frame.Modern&&!SupportsHome(frame.Session))throw Bad();
            if(frame.Command!=null&&link.LastChange?.Id==frame.Command.Id&&link.LastChange!=frame.Command)throw Bad();
            foreach (var edit in frame.Edits)
                if (link.Received.TryGetValue(edit.Id, out var existing) && existing != edit) throw Bad();

            bool initial=link.Remote.Length==0;
            link.Remote = frame.Session;
            if(host&&initial&&link.Connected&&frame.Rows.Count==0)ReconcilePayments(peer,frame.Rows);
            if (!frame.Rows.SequenceEqual(link.Rows))
            {
                if(host&&link.Connected)
                {
                    if(!initial)TrackPublications(peer,link,frame);
                    ReconcilePayments(peer,frame.Rows);
                }
                link.Rows = frame.Rows;
                changed = link.Connected;
            }
            if(frame.Modern)changed|=ProcessHousehold(peer,link,frame,ref homeFailure);
            // Requests and replies are sent together with the catalogue, and stay
            // in the frame until the corresponding side observes the response.
            foreach (var (id, ok) in frame.Results)
                if (link.Pending.Remove(id, out var sent))
                {
                    if(host&&ok){RecordSubscription(sent.Origin??Host,"edit",sent.Edit.Key);changed=true;}
                    failed |= Finish(sent, ok);
                }
            foreach (var id in link.Received.Keys.ToArray())
            {
                if (frame.Edits.Any(e => e.Id == id)) continue;
                link.Received.Remove(id);
                link.Results.Remove(id);
                if (host)
                    foreach (var other in links.Values) CancelForwarding(other, peer, id);
            }
            foreach (var request in frame.Edits)
            {
                if (!link.Received.TryAdd(request.Id, request)) continue;
                // The authenticated sender must have been offered this exact
                // key and revision. The owner checks its own consent again.
                if (host&&!Allowed(peer)||!link.Offered.Contains((request.Target, request.Key, request.Revision)))
                {
                    link.Results[request.Id] = false;
                    continue;
                }
                if (host && request.Target != Host)
                {
                    if (!Forward(peer, request)) link.Results[request.Id] = false;
                    continue;
                }
                try
                {
                    if(ApplyLocal(request))
                    {
                        changed=true;
                        if(host)RecordSubscription(peer,"edit",request.Key);
                    }
                    link.Results[request.Id] = true;
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    link.Results[request.Id] = false;
                }
            }
        }
        if (changed) Changed?.Invoke();
        if (failed) Error?.Invoke(Conflict);
        if (homeFailure) Error?.Invoke(RefreshRequired);
    }

    bool Forward(string peer, Request request)
    {
        if (peer == request.Target || !links.TryGetValue(request.Target, out var owner) || !owner.Connected ||
            owner.Pending.Count >= MaxRequests ||
            !owner.Rows.Any(row => row.Key == request.Key && row.Revision == request.Revision)) return false;
        // Don't expose the origin, or let two initiators collide on a request ID.
        var forwarded = request with { Id = Token(), Target = Self };
        owner.Pending.Add(forwarded.Id, new Outgoing(forwarded, peer, request.Id));
        return true;
    }

    bool ApplyLocal(Request request)
    {
        RefreshLocal();
        if (!local.TryGetValue(request.Key, out var owned) || owned.Offer.Revision != request.Revision ||
            !approvals.TryGetValue(owned.Original.Id, out var key) || key != request.Key)
            throw new InvalidDataException(Conflict);
        if (owned.Offer.Data == request.Data) return false;
        // Keep the owner's real ID, reminder settings and all other private fields.
        var value = owned.Original.Copy();
        if (value.Period != request.Data.Period || value.Date != request.Data.Date) value.Anchor = 0;
        value.Name = request.Data.Name;
        value.Amount = request.Data.Amount;
        value.Date = request.Data.Date;
        value.Period = request.Data.Period;
        value.Active = request.Data.Active;
        ledger.SaveEdit(value, owned.Original);
        RefreshLocal(false);
        return true;
    }

    // Use an explicit allowlist in both directions. In particular a member's
    // publication never supplies an owner identifier, label, profile or local ID.
    string Write(Frame frame)
    {
        if (frame.Rows.Count > MaxRows) throw new InvalidDataException(Full);
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer))
        {
            void WriteData(string key, string revision, Fields data)
            {
                w.WriteString("key", key);
                w.WriteString("revision", revision);
                w.WriteString("name", data.Name);
                w.WriteNumber("amount", data.Amount);
                w.WriteString("date", data.Date);
                w.WriteString("period", data.Period);
                w.WriteBoolean("active", data.Active);
            }
            w.WriteStartObject();
            w.WriteNumber("family", frame.Modern?2:1);
            w.WriteBoolean("host", host);
            w.WriteString("session", frame.Session);
            w.WriteString("seen", frame.Seen);
            w.WriteStartArray("items");
            foreach (var row in frame.Rows)
            {
                w.WriteStartObject();
                if (host)
                {
                    w.WriteString("owner", row.Owner);
                    w.WriteString("label", row.Label);
                }
                w.WriteString("currency", row.Currency);
                WriteData(row.Key, row.Revision, row.Data);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("edits");
            foreach (var edit in frame.Edits)
            {
                w.WriteStartObject();
                w.WriteString("id", edit.Id);
                w.WriteString("target", edit.Target);
                WriteData(edit.Key, edit.Revision, edit.Data);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartObject("results");
            foreach (var pair in frame.Results) w.WriteBoolean(pair.Key, pair.Value);
            w.WriteEndObject();
            if(frame.Modern)
            {
                w.WritePropertyName("home");
                if(host)JsonSerializer.Serialize(w,frame.Reply!,HomeJson.Default.HomeReply);
                else if(frame.Command!=null)JsonSerializer.Serialize(w,frame.Command,HomeJson.Default.HomeChange);
                else w.WriteNullValue();
            }
            w.WriteEndObject();
        }
        if (buffer.WrittenCount > MaxFrame) throw new InvalidDataException(Full);
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    static bool ValidLabel(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 40 && !name.Any(char.IsControl);

    static void CheckShape(JsonElement obj, params string[] fields)
    {
        if (obj.ValueKind != JsonValueKind.Object || obj.GetPropertyCount() != fields.Length) throw Bad();
        foreach (var field in fields)
            if (!obj.TryGetProperty(field, out _)) throw Bad();
    }

    static string TokenField(JsonElement item, string name)
    {
        string? value = item.GetProperty(name).GetString();
        return IsToken(value) ? value! : throw Bad();
    }

    static string Text(JsonElement item, string name) => item.GetProperty(name).GetString() ?? throw Bad();

    static Fields ReadData(JsonElement item, string key)
    {
        var data = new Fields(Text(item, "name"), item.GetProperty("amount").GetDecimal(),
            Text(item, "date"), Text(item, "period"), item.GetProperty("active").GetBoolean());
        data.AsEntry(key);
        return data;
    }

    Frame Read(string json, string peer, string label)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxFrame) throw Bad();
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8,AllowDuplicateProperties=false });
            var root = doc.RootElement;
            int version=root.GetProperty("family").GetInt32();
            if(version==2)CheckShape(root, "family", "host", "session", "seen", "items", "edits", "results","home");
            else CheckShape(root, "family", "host", "session", "seen", "items", "edits", "results");
            if (version is not (1 or 2) || root.GetProperty("host").GetBoolean() == host)
                throw Bad();
            var items = root.GetProperty("items");
            var edits = root.GetProperty("edits");
            var results = root.GetProperty("results");
            if (items.GetArrayLength() > MaxRows || edits.GetArrayLength() > MaxRequests ||
                results.GetPropertyCount() > MaxRequests) throw Bad();
            var frame = new Frame(TokenField(root, "session"), Text(root, "seen"), [], [], new());
            if(version==2)ReadHousehold(root.GetProperty("home"),frame);
            var unique = new HashSet<(string, string)>();
            foreach (var item in items.EnumerateArray())
            {
                if (host)
                    CheckShape(item, "currency", "key", "revision", "name", "amount", "date", "period", "active");
                else
                    CheckShape(item, "owner", "label", "currency", "key", "revision", "name", "amount", "date", "period", "active");
                string owner = host ? peer : Text(item, "owner");
                string title = host ? label : Text(item, "label");
                string key = TokenField(item, "key");
                if (owner != Host && !IsToken(owner) || !ValidLabel(title) || !unique.Add((owner, key))) throw Bad();
                var currency = Text(item, "currency");
                new Profile { Currency = currency }.Validate();
                frame.Rows.Add(new Row(owner, title, currency, key, TokenField(item, "revision"), ReadData(item, key)));
            }
            var ids = new HashSet<string>();
            foreach (var edit in edits.EnumerateArray())
            {
                CheckShape(edit, "id", "target", "key", "revision", "name", "amount", "date", "period", "active");
                string target = Text(edit, "target");
                if (host ? target != Host && !IsToken(target) : target != Self) throw Bad();
                string id = TokenField(edit, "id");
                if (!ids.Add(id)) throw Bad();
                string key = TokenField(edit, "key");
                frame.Edits.Add(new Request(id, target, key, TokenField(edit, "revision"), ReadData(edit, key)));
            }
            foreach (var result in results.EnumerateObject())
                if (!IsToken(result.Name) || !frame.Results.TryAdd(result.Name, result.Value.GetBoolean())) throw Bad();
            return frame;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException or ArgumentException or KeyNotFoundException)
        {
            throw new InvalidDataException(Invalid, ex);
        }
    }
}
