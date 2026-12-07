namespace ErrorOrX.Samples.Api.Domain;

public interface IOrderService
{
    Order Create(CreateOrderRequest request);
    Order? GetById(Guid id);
    List<Order> GetAll();
    Order? Update(Guid id, UpdateOrderRequest request);
    bool Delete(Guid id);
}

/// <summary>
///     In-memory store, registered as a singleton in Program.cs so every request sees the same orders.
///     One order is seeded with a fixed ID so the requests in requests.http work as written.
/// </summary>
public sealed class OrderService : IOrderService
{
    private readonly Lock _gate = new();
    private readonly List<Order> _orders;
    private readonly TimeProvider _timeProvider;

    public OrderService(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        _orders =
        [
            new Order(
                Guid.Parse("00000000-0000-0000-0000-000000000001"),
                "Jane Doe",
                "jane@example.com",
                [new OrderItem("Widget", 2, 9.99m)],
                19.98m,
                timeProvider.GetUtcNow())
        ];
    }

    public Order Create(CreateOrderRequest request)
    {
        var order = new Order(
            Guid.NewGuid(),
            request.CustomerName,
            request.Email,
            request.Items,
            request.Items.Sum(static i => i.Quantity * i.UnitPrice),
            _timeProvider.GetUtcNow());
        lock (_gate) _orders.Add(order);
        return order;
    }

    public Order? GetById(Guid id)
    {
        lock (_gate) return _orders.Find(o => o.Id == id);
    }

    public List<Order> GetAll()
    {
        lock (_gate) return [.. _orders];
    }

    public Order? Update(Guid id, UpdateOrderRequest request)
    {
        lock (_gate)
        {
            var index = _orders.FindIndex(o => o.Id == id);
            if (index < 0) return null;

            var existing = _orders[index];
            var updated = existing with
            {
                CustomerName = request.CustomerName ?? existing.CustomerName, Email = request.Email ?? existing.Email
            };
            _orders[index] = updated;
            return updated;
        }
    }

    public bool Delete(Guid id)
    {
        lock (_gate) return _orders.RemoveAll(o => o.Id == id) > 0;
    }
}
