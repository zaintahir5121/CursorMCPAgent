using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;

namespace SalesBasic.Infrastructure.Ai;

public sealed class AzureFoundrySpeechService(
    IIntegrationSettings settings,
    IHttpClientFactory httpClientFactory,
    ILogger<AzureFoundrySpeechService> logger) : ISpeechService
{
    private static readonly string[] TtsApiVersions = ["2025-04-01-preview", "2025-03-01-preview", "2024-10-21"];
    private readonly object _gate = new();
    private SpeechStatus? _cached;
    private DateTime _cachedAt;
    private string? _ttsDeployment;
    private string? _sttDeployment;
    private string? _ttsApiVersion;

    public async Task<SpeechStatus> GetStatusAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_cached is not null && DateTime.UtcNow - _cachedAt < TimeSpan.FromSeconds(45))
            {
                return _cached;
            }
        }

        var status = await ProbeAsync(ct);
        lock (_gate)
        {
            _cached = status;
            _cachedAt = DateTime.UtcNow;
        }
        return status;
    }

    public async Task<SpeechAudio?> SpeakAsync(string text, CancellationToken ct = default)
    {
        var line = Sanitize(text);
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var status = await GetStatusAsync(ct);
        if (!status.Tts)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(_ttsDeployment))
        {
            var foundry = await SpeakFoundryAsync(line, ct);
            if (foundry is not null)
            {
                return foundry;
            }
        }

        return await SpeakAzureSpeechAsync(line, ct);
    }

    public async Task<string?> ListenAsync(Stream audio, string contentType, string fileName, CancellationToken ct = default)
    {
        var status = await GetStatusAsync(ct);
        if (!status.Stt || string.IsNullOrWhiteSpace(_sttDeployment))
        {
            return null;
        }

        var options = settings.Current;
        if (!options.HasAzureOpenAi)
        {
            return null;
        }

        try
        {
            using var buffer = new MemoryStream();
            await audio.CopyToAsync(buffer, ct);
            if (buffer.Length < 64)
            {
                return null;
            }

            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
            foreach (var version in TtsApiVersions)
            {
                using var form = new MultipartFormDataContent();
                var file = new ByteArrayContent(buffer.ToArray());
                file.Headers.ContentType = new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(contentType) ? "audio/webm" : contentType);
                form.Add(file, "file", string.IsNullOrWhiteSpace(fileName) ? "speech.webm" : fileName);
                form.Add(new StringContent(_sttDeployment), "model");
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/openai/deployments/{Uri.EscapeDataString(_sttDeployment)}/audio/transcriptions?api-version={version}");
                request.Headers.Add("api-key", options.AzureOpenAiApiKey);
                request.Content = form;
                using var response = await client.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                if (doc.RootElement.TryGetProperty("text", out var text))
                {
                    return text.GetString()?.Trim();
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Foundry speech-to-text failed");
        }

        return null;
    }

    private async Task<SpeechStatus> ProbeAsync(CancellationToken ct)
    {
        var options = settings.Current;
        _ttsDeployment = null;
        _sttDeployment = null;
        _ttsApiVersion = null;

        if (options.HasAzureOpenAi)
        {
            var ttsNames = Candidates(options.SpeechTtsDeployment, "salesbasic-tts", "gpt-4o-mini-tts", "tts", "tts-hd").ToArray();
            var sttNames = Candidates(options.SpeechSttDeployment, "salesbasic-stt", "gpt-4o-mini-transcribe", "whisper", "gpt-4o-transcribe").ToArray();
            var ttsHits = await Task.WhenAll(ttsNames.Select(name => ProbeTtsAsync(name, ct)));
            var sttHits = await Task.WhenAll(sttNames.Select(name => ProbeSttAsync(name, ct)));
            _ttsDeployment = ttsNames.Zip(ttsHits).FirstOrDefault(pair => pair.Second).First;
            _sttDeployment = sttNames.Zip(sttHits).FirstOrDefault(pair => pair.Second).First;
        }

        var classic = options.HasAzureSpeech && await ProbeAzureSpeechAsync(ct);
        var tts = !string.IsNullOrWhiteSpace(_ttsDeployment) || classic;
        var provider = !string.IsNullOrWhiteSpace(_ttsDeployment) ? "foundry" : classic ? "azure-speech" : "browser";
        var voice = provider == "foundry"
            ? (string.IsNullOrWhiteSpace(options.SpeechVoice) ? "coral" : options.SpeechVoice)
            : provider == "azure-speech"
                ? (string.IsNullOrWhiteSpace(options.AzureSpeechVoice) ? "en-US-AvaNeural" : options.AzureSpeechVoice)
                : "browser";

        return new SpeechStatus
        {
            Tts = tts,
            Stt = !string.IsNullOrWhiteSpace(_sttDeployment),
            Provider = provider,
            Voice = voice
        };
    }

    private async Task<bool> ProbeTtsAsync(string deployment, CancellationToken ct)
    {
        if (!await DeploymentExistsAsync(deployment, ct))
        {
            return false;
        }

        var audio = await SpeakFoundryAsync("Hi.", ct, deployment);
        return audio is { Bytes.Length: > 200 };
    }

    private async Task<SpeechAudio?> SpeakFoundryAsync(string text, CancellationToken ct, string? deployment = null)
    {
        var options = settings.Current;
        if (!options.HasAzureOpenAi)
        {
            return null;
        }

        var name = deployment ?? _ttsDeployment;
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
        var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
        var voice = string.IsNullOrWhiteSpace(options.SpeechVoice) ? "coral" : options.SpeechVoice.Trim();
        var versions = string.IsNullOrWhiteSpace(_ttsApiVersion) ? TtsApiVersions : [_ttsApiVersion, .. TtsApiVersions];
        var payload = JsonSerializer.Serialize(new
        {
            model = name,
            input = text,
            voice,
            response_format = "mp3",
            instructions = "Speak as a warm, natural sales agent. Calm pace, clear, human, not robotic."
        });

        foreach (var version in versions.Distinct())
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/openai/deployments/{Uri.EscapeDataString(name)}/audio/speech?api-version={version}");
                request.Headers.Add("api-key", options.AzureOpenAiApiKey);
                request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var response = await client.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    continue;
                }

                var bytes = await response.Content.ReadAsByteArrayAsync(ct);
                if (bytes.Length < 200)
                {
                    continue;
                }

                _ttsApiVersion = version;
                var type = response.Content.Headers.ContentType?.MediaType ?? "audio/mpeg";
                return new SpeechAudio { Bytes = bytes, ContentType = type };
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Foundry TTS call failed for {Deployment}", name);
            }
        }

        return null;
    }

    private Task<bool> ProbeSttAsync(string deployment, CancellationToken ct) =>
        DeploymentExistsAsync(deployment, ct);

    private async Task<bool> DeploymentExistsAsync(string deployment, CancellationToken ct)
    {
        var options = settings.Current;
        var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
        var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{endpoint}/openai/deployments/{Uri.EscapeDataString(deployment)}?api-version=2023-03-15-preview");
            request.Headers.Add("api-key", options.AzureOpenAiApiKey);
            using var response = await client.SendAsync(request, ct);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Speech deployment probe failed for {Deployment}", deployment);
            return false;
        }
    }

    private async Task<bool> ProbeAzureSpeechAsync(CancellationToken ct)
    {
        var audio = await SpeakAzureSpeechAsync("Hi.", ct);
        return audio is { Bytes.Length: > 200 };
    }

    private async Task<SpeechAudio?> SpeakAzureSpeechAsync(string text, CancellationToken ct)
    {
        var options = settings.Current;
        if (!options.HasAzureSpeech)
        {
            return null;
        }

        try
        {
            var region = options.AzureSpeechRegion.Trim();
            var voice = string.IsNullOrWhiteSpace(options.AzureSpeechVoice) ? "en-US-AvaNeural" : options.AzureSpeechVoice.Trim();
            var ssml = $"<speak version='1.0' xml:lang='en-US'><voice name='{System.Security.SecurityElement.Escape(voice)}'>{System.Security.SecurityElement.Escape(text)}</voice></speak>";
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{region}.tts.speech.microsoft.com/cognitiveservices/v1");
            request.Headers.Add("Ocp-Apim-Subscription-Key", options.AzureSpeechKey);
            request.Headers.Add("X-Microsoft-OutputFormat", "audio-24khz-48kbitrate-mono-mp3");
            request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            return bytes.Length < 200 ? null : new SpeechAudio { Bytes = bytes, ContentType = "audio/mpeg" };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Azure Speech TTS failed");
            return null;
        }
    }

    private static IEnumerable<string> Candidates(string configured, params string[] fallbacks)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            yield return configured.Trim();
        }

        foreach (var name in fallbacks)
        {
            if (!string.Equals(name, configured, StringComparison.OrdinalIgnoreCase))
            {
                yield return name;
            }
        }
    }

    private static string Sanitize(string text)
    {
        var plain = (text ?? string.Empty)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();
        return plain.Length <= 800 ? plain : plain[..800];
    }
}
