namespace ErrorOrX.Samples.Api.Domain;

/// <summary>
///     In-memory store, registered as a singleton in Program.cs so every request sees the same todos.
///     The seeded IDs are fixed so the README's example requests work as written.
/// </summary>
public sealed class TodoService : ITodoService
{
    private readonly Lock _gate = new();

    private readonly List<Todo> _todos =
    [
        new(Guid.Parse("550e8400-e29b-41d4-a716-446655440000"), "Walk the dog"),
        new(Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8"), "Do the dishes")
    ];

    public async Task<ErrorOr<List<Todo>>> GetAllAsync(CancellationToken ct)
    {
        await Task.Delay(10, ct); // Simulate I/O
        lock (_gate) return _todos.ToList();
    }

    public async Task<ErrorOr<Todo>> GetByIdAsync(Guid id, CancellationToken ct)
    {
        await Task.Delay(10, ct); // Simulate I/O
        Todo? todo;
        lock (_gate) todo = _todos.Find(t => t.Id == id);
        return todo.OrNotFound($"Todo {id} not found");
    }

    public async Task<ErrorOr<Todo>> CreateAsync(CreateTodoRequest request, CancellationToken ct)
    {
        await Task.Delay(10, ct); // Simulate I/O
        var todo = new Todo(Guid.NewGuid(), request.Title);
        lock (_gate) _todos.Add(todo);
        return todo;
    }

    public async Task<ErrorOr<Updated>> UpdateAsync(Guid id, UpdateTodoRequest request, CancellationToken ct)
    {
        await Task.Delay(10, ct); // Simulate I/O
        lock (_gate)
        {
            var index = _todos.FindIndex(t => t.Id == id);
            if (index < 0) return Error.NotFound("Todo.NotFound", $"Todo {id} not found");

            _todos[index] = _todos[index] with { Title = request.Title, IsComplete = request.IsComplete };
        }

        return new Updated();
    }

    public async Task<ErrorOr<Deleted>> DeleteAsync(Guid id, CancellationToken ct)
    {
        await Task.Delay(10, ct); // Simulate I/O
        bool removed;
        lock (_gate) removed = _todos.RemoveAll(t => t.Id == id) > 0;
        return removed
            ? new Deleted()
            : Error.NotFound("Todo.NotFound", $"Todo {id} not found");
    }
}
