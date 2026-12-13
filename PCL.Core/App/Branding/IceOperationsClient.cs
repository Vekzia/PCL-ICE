using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace PCL.Core.App.Branding;

/// <summary>Source-bound, validated Ice operations cache. Legacy CE cache files are never read.</summary>
public sealed class IceOperationsClient(HttpClient client, EndpointCatalog endpoints, string cacheRoot)
{
    private const int MaxDocumentBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan MaxCacheAge = TimeSpan.FromDays(7);
    private static readonly SemaphoreSlim WriteLock = new(1, 1);

    public Task<IceAnnouncementDocument> GetAnnouncementsAsync(IceReleaseTarget target, CancellationToken token = default) =>
        ReadAsync(endpoints.Announcements, "announcements", target,
            json => IceAnnouncementDocument.Parse(json, endpoints.Brand.RepositorySlug), token);

    public Task<IceReleaseCatalog> GetReleasesAsync(IceReleaseTarget target, CancellationToken token = default) =>
        ReadAsync(endpoints.ReleaseCatalog, "releases", target,
            json => IceReleaseCatalog.Parse(json, endpoints.Brand.RepositorySlug), token);

    private async Task<T> ReadAsync<T>(Uri endpoint, string category, IceReleaseTarget target,
        Func<string, T> parse, CancellationToken token)
    {
        target.Validate();
        var sourceHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint.AbsoluteUri)))[..16];
        var directory = Path.Combine(cacheRoot, endpoints.Brand.CacheNamespace, target.Flavor, target.Rid, sourceHash);
        var path = Path.Combine(directory, category + ".v1.json");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            request.Headers.TryAddWithoutValidation("User-Agent", endpoints.Brand.UserAgent);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxDocumentBytes) throw new InvalidDataException("Ice operations document is too large.");
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            using var output = new MemoryStream();
            var buffer = new byte[16_384];
            int read;
            while ((read = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) != 0)
            {
                if (output.Length + read > MaxDocumentBytes) throw new InvalidDataException("Ice operations document is too large.");
                output.Write(buffer, 0, read);
            }
            var text = Encoding.UTF8.GetString(output.ToArray());
            var parsed = parse(text);
            await SaveAsync(path, new CacheEnvelope(1, endpoint.AbsoluteUri, DateTimeOffset.UtcNow, text), token).ConfigureAwait(false);
            return parsed;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            var cached = TryReadCache(path, endpoint, parse);
            if (cached.HasValue) return cached.Value!;
            throw;
        }
    }

    private static (bool HasValue, T? Value) TryReadCache<T>(string path, Uri source, Func<string, T> parse)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > MaxDocumentBytes * 3L) return (false, default);
            var cached = JsonSerializer.Deserialize<CacheEnvelope>(File.ReadAllText(path));
            if (cached is null || cached.SchemaVersion != 1 || cached.Source != source.AbsoluteUri
                || cached.FetchedAt > DateTimeOffset.UtcNow.AddMinutes(5)
                || DateTimeOffset.UtcNow - cached.FetchedAt > MaxCacheAge) return (false, default);
            return (true, parse(cached.Payload));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return (false, default);
        }
    }

    private static async Task SaveAsync(string path, CacheEnvelope envelope, CancellationToken token)
    {
        await WriteLock.WaitAsync(token).ConfigureAwait(false);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(envelope), token).ConfigureAwait(false);
            File.Move(temporary, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Valid network content remains usable even on a read-only cache volume.
        }
        finally
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            WriteLock.Release();
        }
    }

    private sealed record CacheEnvelope(
        [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
        [property: JsonPropertyName("source")] string Source,
        [property: JsonPropertyName("fetchedAt")] DateTimeOffset FetchedAt,
        [property: JsonPropertyName("payload")] string Payload);
}
