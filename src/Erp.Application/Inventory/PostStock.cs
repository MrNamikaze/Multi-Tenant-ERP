using Erp.Domain.Modules.Inventory;

namespace Erp.Application.Inventory;

public sealed record PostStock(Guid RequestId, StockAction Action, Guid ProductId, Guid? SourceId,
    Guid? DestinationId, int Quantity, string Reference);
