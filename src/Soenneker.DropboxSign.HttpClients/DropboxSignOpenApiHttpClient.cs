using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using Microsoft.Extensions.Configuration;
using Soenneker.Dtos.HttpClientOptions;
using Soenneker.Extensions.Configuration;
using Soenneker.DropboxSign.HttpClients.Abstract;
using Soenneker.Utils.HttpClientCache.Abstract;

namespace Soenneker.DropboxSign.HttpClients;

///<inheritdoc cref="IDropboxSignOpenApiHttpClient"/>
public sealed class DropboxSignOpenApiHttpClient : IDropboxSignOpenApiHttpClient
{
    private readonly IHttpClientCache _httpClientCache;
    private readonly IConfiguration _config;
    private const string _cacheKeyPrefix = nameof(DropboxSignOpenApiHttpClient) + ":";
    private readonly string _cacheKey = string.Create(_cacheKeyPrefix.Length + 32, Guid.NewGuid(), static (buffer, id) =>
    {
        _cacheKeyPrefix.AsSpan().CopyTo(buffer);
        id.TryFormat(buffer[_cacheKeyPrefix.Length..], out _, "N");
    });

    private static readonly Uri _prodBaseAddress = new("https://api.hellosign.com/v3");

    public DropboxSignOpenApiHttpClient(IHttpClientCache httpClientCache, IConfiguration config)
    {
        _httpClientCache = httpClientCache;
        _config = config;
    }

    public ValueTask<HttpClient> Get(CancellationToken cancellationToken = default)
    {
        return _httpClientCache.Get(_cacheKey, _config, static config =>
        {
            string? baseUrl = config["DropboxSign:ClientBaseUrl"];
            var apiKey = config.GetStringStrict("DropboxSign:ApiKey");
            string authHeaderName = config["DropboxSign:AuthHeaderName"] ?? "Authorization";
            string? authHeaderValueTemplate = config["DropboxSign:AuthHeaderValueTemplate"];
            string authHeaderValue = authHeaderValueTemplate is null
                ? CreateBasicHeader(apiKey)
                : authHeaderValueTemplate.Replace("{token}", apiKey, StringComparison.Ordinal);

            return new HttpClientOptions
            {
                BaseAddress = baseUrl is null ? _prodBaseAddress : new Uri(baseUrl),
                DefaultRequestHeaders = new Dictionary<string, string>
                {
                    {authHeaderName, authHeaderValue},
                }
            };
        }, cancellationToken);
    }

    private static string CreateBasicHeader(string apiKey)
    {
        const string prefix = "Basic ";
        int byteCount = checked(Encoding.UTF8.GetByteCount(apiKey) + 1);
        int length = checked(prefix.Length + (byteCount + 2) / 3 * 4);
        return string.Create(length, (apiKey, byteCount), static (destination, state) =>
        {
            prefix.AsSpan().CopyTo(destination);
            Span<byte> bytes = state.byteCount <= 256 ? stackalloc byte[state.byteCount] : new byte[state.byteCount];
            try
            {
                Encoding.UTF8.GetBytes(state.apiKey, bytes);
                bytes[^1] = (byte)':';
                Convert.TryToBase64Chars(bytes, destination[prefix.Length..], out _);
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
            }
        });
    }

    public void Dispose()
    {
        _httpClientCache.RemoveSync(_cacheKey);
    }

    public ValueTask DisposeAsync()
    {
        return _httpClientCache.Remove(_cacheKey);
    }
}
