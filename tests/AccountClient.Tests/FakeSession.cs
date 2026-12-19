using Microsoft.AspNetCore.Http;

namespace AccountClient.Tests;

/// <summary>In-memory ISession backed by a dictionary.</summary>
public class FakeSession : ISession
{
    public Dictionary<string, byte[]> Store { get; } = new();
    public bool IsAvailable => true;
    public string Id { get; } = Guid.NewGuid().ToString();
    public IEnumerable<string> Keys => Store.Keys;
    public void Clear() => Store.Clear();
    public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void Remove(string key) => Store.Remove(key);
    public void Set(string key, byte[] value) => Store[key] = value;
    public bool TryGetValue(string key, out byte[] value) => Store.TryGetValue(key, out value!);
}
