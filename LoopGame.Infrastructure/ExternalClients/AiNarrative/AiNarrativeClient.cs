using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using LoopGame.Application.Dtos.AiNarrative.Requests;
using LoopGame.Application.Dtos.AiNarrative.Responses;
using LoopGame.Application.IServices.LearningAndContentServices;
using Microsoft.Extensions.Options;

namespace LoopGame.Infrastructure.ExternalClients.AiNarrative;

public sealed class AiNarrativeClient(
    HttpClient httpClient,
    IOptions<AiNarrativeOptions> options) : IAiNarrativeClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Task<AiNarrativeGenerationResponse> GenerateAsync(
        AiNarrativeGenerationRequest request,
        CancellationToken cancellationToken) =>
        PostAsync<AiNarrativeGenerationRequest, AiNarrativeGenerationResponse>("/generate", request, cancellationToken);

    public Task<AiNarrativeGenerationResponse> RepairAsync(
        AiNarrativeRepairRequest request,
        CancellationToken cancellationToken) =>
        PostAsync<AiNarrativeRepairRequest, AiNarrativeGenerationResponse>("/repair", request, cancellationToken);

    private async Task<TResponse> PostAsync<TRequest, TResponse>(
        string path,
        TRequest payload,
        CancellationToken cancellationToken)
    {
        var requestBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        if (requestBytes.Length > options.Value.MaxRequestSizeBytes)
            throw new AiNarrativeClientException("AI narrative request exceeds the configured size limit.");

        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new ByteArrayContent(requestBytes)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (!string.IsNullOrWhiteSpace(options.Value.Provider))
            request.Headers.TryAddWithoutValidation("X-Model-Provider", options.Value.Provider);

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var status = (int)response.StatusCode;
            if (response.StatusCode == HttpStatusCode.RequestTimeout || status == 504)
                throw new AiNarrativeTimeoutException();
            var message = status == 429
                ? "AI narrative provider rejected the request due to rate limiting."
                : "AI narrative provider returned an unsuccessful response.";
            throw new AiNarrativeClientException(message);
        }

        if (response.Content.Headers.ContentLength > options.Value.MaxResponseSizeBytes)
            throw new AiNarrativeClientException("AI narrative response exceeds the configured size limit.");

        var responseBytes = await ReadBoundedAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            options.Value.MaxResponseSizeBytes,
            cancellationToken);

        try
        {
            return JsonSerializer.Deserialize<TResponse>(responseBytes, JsonOptions)
                ?? throw new AiNarrativeClientException("AI narrative response body was empty.");
        }
        catch (JsonException ex)
        {
            throw new AiNarrativeClientException("AI narrative response was not valid JSON for the agreed contract.", ex);
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(
        Stream stream,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        await using (stream)
        using (var output = new MemoryStream(Math.Min(maxBytes, 16 * 1024)))
        {
            var buffer = new byte[8192];
            while (true)
            {
                var read = await stream.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                    break;
                if (output.Length + read > maxBytes)
                    throw new AiNarrativeClientException("AI narrative response exceeds the configured size limit.");
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            return output.ToArray();
        }
    }
}
