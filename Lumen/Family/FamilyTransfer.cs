namespace Lumen;

public sealed partial class LumenView
{
    public bool FamilyTransferPending => !closed && family.Board?.HasPendingTransfers == true;
}
