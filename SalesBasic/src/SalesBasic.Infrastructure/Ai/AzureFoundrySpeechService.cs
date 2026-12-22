using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SalesBasic.Core.Abstractions;
using SalesBasic.Core.Sales;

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
    private string _speechLanguage = "en";
    private string? _listenToken;
    private DateTime _listenTokenAt;

    public async Task<SpeechStatus> GetStatusAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_cached is not null && DateTime.UtcNow - _cachedAt < TimeSpan.FromMinutes(10))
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

    public async Task<SpeechAudio?> SpeakAsync(string text, CancellationToken ct = default, string? language = null)
    {
        _speechLanguage = ConversationLanguage.Detect(text, language);
        var line = SpokenSalesText.ForSpeech(text);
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

    public async Task<string?> ListenAsync(Stream audio, string contentType, string fileName, CancellationToken ct = default, string? language = null)
    {
        _speechLanguage = ConversationLanguage.Normalize(language) == ConversationLanguage.Auto
            ? "en"
            : ConversationLanguage.Normalize(language);
        var status = await GetStatusAsync(ct);
        if (!status.Stt)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        await audio.CopyToAsync(buffer, ct);
        if (buffer.Length < 64)
        {
            return null;
        }

        var bytes = buffer.ToArray();
        if (!string.IsNullOrWhiteSpace(_sttDeployment))
        {
            var foundry = await ListenFoundryAsync(bytes, contentType, fileName, ct);
            if (!string.IsNullOrWhiteSpace(foundry))
            {
                return foundry;
            }
        }

        return await ListenAzureSpeechAsync(bytes, contentType, ct);
    }

    public async Task<SpeechListenTicket?> IssueListenTicketAsync(CancellationToken ct = default)
    {
        var options = settings.Current;
        if (!options.HasAzureSpeech)
        {
            return null;
        }

        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(_listenToken) && DateTime.UtcNow - _listenTokenAt < TimeSpan.FromMinutes(8))
            {
                return new SpeechListenTicket { Token = _listenToken, Region = options.EffectiveSpeechRegion };
            }
        }

        try
        {
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            var region = options.EffectiveSpeechRegion;
            using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{region}.api.cognitive.microsoft.com/sts/v1.0/issueToken");
            request.Headers.Add("Ocp-Apim-Subscription-Key", options.AzureSpeechKey);
            request.Content = new StringContent(string.Empty);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Azure Speech listen ticket failed with {Status}", (int)response.StatusCode);
                return null;
            }

            var token = (await response.Content.ReadAsStringAsync(ct)).Trim();
            if (string.IsNullOrWhiteSpace(token))
            {
                return null;
            }

            lock (_gate)
            {
                _listenToken = token;
                _listenTokenAt = DateTime.UtcNow;
            }

            return new SpeechListenTicket { Token = token, Region = region };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Azure Speech listen ticket failed");
            return null;
        }
    }

    public async Task<SpeechAvatarTicket?> IssueAvatarTicketAsync(CancellationToken ct = default)
    {
        var listen = await IssueListenTicketAsync(ct);
        if (listen is null)
        {
            return null;
        }

        var options = settings.Current;
        try
        {
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://{listen.Region}.tts.speech.microsoft.com/cognitiveservices/avatar/relay/token/v1");
            request.Headers.Add("Ocp-Apim-Subscription-Key", options.AzureSpeechKey);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Azure Speech avatar relay failed with {Status}", (int)response.StatusCode);
                return null;
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            var urls = root.TryGetProperty("Urls", out var urlNode) && urlNode.ValueKind == JsonValueKind.Array
                ? urlNode.EnumerateArray().Select(item => item.GetString() ?? string.Empty).Where(url => url.StartsWith("turn:", StringComparison.OrdinalIgnoreCase)).ToList()
                : [];
            var username = root.TryGetProperty("Username", out var userNode) ? userNode.GetString() : null;
            var credential = root.TryGetProperty("Password", out var passNode) ? passNode.GetString() : null;
            if (urls.Count == 0 || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(credential))
            {
                return null;
            }

            return new SpeechAvatarTicket
            {
                Token = listen.Token,
                Region = listen.Region,
                Voice = "en-US-AvaNeural",
                Character = "lisa",
                Style = "casual-sitting",
                IceUrls = urls,
                IceUsername = username,
                IceCredential = credential
            };
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Azure Speech avatar ticket failed");
            return null;
        }
    }

    private async Task<string?> ListenFoundryAsync(byte[] bytes, string contentType, string fileName, CancellationToken ct)
    {
        var options = settings.Current;
        if (!options.HasAzureOpenAi || string.IsNullOrWhiteSpace(_sttDeployment))
        {
            return null;
        }

        if (string.Equals(_sttDeployment, "v1", StringComparison.OrdinalIgnoreCase))
        {
            return await ListenFoundryV1Async(bytes, contentType, fileName, ct);
        }

        try
        {
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
            foreach (var version in TtsApiVersions)
            {
                using var form = new MultipartFormDataContent();
                var file = new ByteArrayContent(bytes);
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

    private async Task<string?> ListenAzureSpeechAsync(byte[] bytes, string contentType, CancellationToken ct)
    {
        var options = settings.Current;
        if (!options.HasAzureSpeech)
        {
            return null;
        }

        try
        {
            var region = options.EffectiveSpeechRegion;
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            var type = string.IsNullOrWhiteSpace(contentType) ? "audio/wav" : contentType;
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://{region}.stt.speech.microsoft.com/speech/recognition/conversation/cognitiveservices/v1?language={ConversationLanguage.Locale(_speechLanguage)}&format=simple");
            request.Headers.Add("Ocp-Apim-Subscription-Key", options.AzureSpeechKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = new ByteArrayContent(bytes);
            // MediaTypeHeaderValue.Parse rejects the spaced Azure Speech wav content type.
            var speechType = type.Contains("wav", StringComparison.OrdinalIgnoreCase)
                ? "audio/wav; codecs=audio/pcm; samplerate=16000"
                : type;
            request.Content.Headers.TryAddWithoutValidation("Content-Type", speechType);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Azure Speech listen failed with {Status}", (int)response.StatusCode);
                return null;
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("DisplayText", out var display))
            {
                return display.GetString()?.Trim();
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Azure Speech listen failed");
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
            if (string.IsNullOrWhiteSpace(_ttsDeployment) && await ProbeTtsV1Async(ct))
            {
                _ttsDeployment = "v1";
            }

            if (string.IsNullOrWhiteSpace(_sttDeployment) && await ProbeSttV1Async(ct))
            {
                _sttDeployment = "v1";
            }
        }

        var classic = options.HasAzureSpeech && await ProbeAzureSpeechAsync(ct);
        var tts = !string.IsNullOrWhiteSpace(_ttsDeployment) || classic;
        var stt = !string.IsNullOrWhiteSpace(_sttDeployment) || classic;
        var provider = !string.IsNullOrWhiteSpace(_ttsDeployment) ? "foundry" : classic ? "azure-speech" : "browser";
        var sttProvider = !string.IsNullOrWhiteSpace(_sttDeployment) ? "foundry" : classic ? "azure-speech" : "browser";
        var voice = provider == "foundry"
            ? (string.IsNullOrWhiteSpace(options.SpeechVoice) ? "marin" : options.SpeechVoice)
            : provider == "azure-speech"
                ? (string.IsNullOrWhiteSpace(options.AzureSpeechVoice) ? "en-US-Ava:DragonHDLatestNeural" : options.AzureSpeechVoice)
                : "browser";
        var missing = tts && stt
            ? null
            : "Deploy gpt-4o-mini-tts and gpt-4o-mini-transcribe in Azure AI Foundry, or set AZURE_SPEECH_KEY and AZURE_SPEECH_REGION.";

        return new SpeechStatus
        {
            Tts = tts,
            Stt = stt,
            Provider = provider,
            SttProvider = sttProvider,
            Voice = voice,
            Missing = missing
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

        if (string.Equals(name, "v1", StringComparison.OrdinalIgnoreCase))
        {
            return await SpeakFoundryV1Async(text, ct);
        }

        var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
        var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
        var preferred = string.IsNullOrWhiteSpace(options.SpeechVoice) ? "marin" : options.SpeechVoice.Trim();
        var spokenLanguage = ConversationLanguage.Name(_speechLanguage);
        var versions = string.IsNullOrWhiteSpace(_ttsApiVersion) ? TtsApiVersions : [_ttsApiVersion, .. TtsApiVersions];
        foreach (var voice in new[] { preferred, "sage", "coral" }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var payload = JsonSerializer.Serialize(new
            {
                model = name,
                input = text,
                voice,
                response_format = "mp3",
                instructions = SpokenSalesText.FoundryInstructions() + " Speak in " + spokenLanguage + "."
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

    private async Task<bool> ProbeTtsV1Async(CancellationToken ct)
    {
        var audio = await SpeakFoundryV1Async("Hi.", ct);
        return audio is { Bytes.Length: > 200 };
    }

    private async Task<bool> ProbeSttV1Async(CancellationToken ct)
    {
        var options = settings.Current;
        if (!options.HasAzureOpenAi)
        {
            return false;
        }

        try
        {
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
            using var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent([0, 1, 2, 3]), "file", "probe.webm");
            form.Add(new StringContent("gpt-4o-mini-transcribe"), "model");
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/openai/v1/audio/transcriptions");
            request.Headers.Add("api-key", options.AzureOpenAiApiKey);
            request.Content = form;
            using var response = await client.SendAsync(request, ct);
            return (int)response.StatusCode is not 404 and not 0;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Foundry v1 transcription probe failed");
            return false;
        }
    }

    private async Task<SpeechAudio?> SpeakFoundryV1Async(string text, CancellationToken ct)
    {
        var options = settings.Current;
        if (!options.HasAzureOpenAi)
        {
            return null;
        }

        var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
        var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
        var preferred = string.IsNullOrWhiteSpace(options.SpeechVoice) ? "marin" : options.SpeechVoice.Trim();
        var spokenLanguage = ConversationLanguage.Name(_speechLanguage);
        foreach (var model in new[] { "gpt-4o-mini-tts", "tts-1-hd", "tts" })
        {
            foreach (var voice in new[] { preferred, "sage", "coral" }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var payload = JsonSerializer.Serialize(new
                {
                    model,
                    input = text,
                    voice,
                    response_format = "mp3",
                    instructions = SpokenSalesText.FoundryInstructions() + " Speak in " + spokenLanguage + "."
                });
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/openai/v1/audio/speech");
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

                    var type = response.Content.Headers.ContentType?.MediaType ?? "audio/mpeg";
                    return new SpeechAudio { Bytes = bytes, ContentType = type };
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Foundry v1 speech call failed for {Model}", model);
                }
            }
        }

        return null;
    }

    private async Task<string?> ListenFoundryV1Async(byte[] bytes, string contentType, string fileName, CancellationToken ct)
    {
        var options = settings.Current;
        if (!options.HasAzureOpenAi)
        {
            return null;
        }

        try
        {
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            var endpoint = options.EffectiveOpenAiEndpoint.TrimEnd('/');
            foreach (var model in new[] { "gpt-4o-mini-transcribe", "whisper-1", "gpt-4o-transcribe" })
            {
                using var form = new MultipartFormDataContent();
                var file = new ByteArrayContent(bytes);
                file.Headers.ContentType = new MediaTypeHeaderValue(string.IsNullOrWhiteSpace(contentType) ? "audio/webm" : contentType);
                form.Add(file, "file", string.IsNullOrWhiteSpace(fileName) ? "speech.webm" : fileName);
                form.Add(new StringContent(model), "model");
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{endpoint}/openai/v1/audio/transcriptions");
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
            logger.LogWarning(ex, "Foundry v1 speech-to-text failed");
        }

        return null;
    }

    private async Task<bool> ProbeAzureSpeechAsync(CancellationToken ct)
    {
        var options = settings.Current;
        if (!options.HasAzureSpeech)
        {
            return false;
        }

        try
        {
            var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"https://{options.EffectiveSpeechRegion}.tts.speech.microsoft.com/cognitiveservices/voices/list");
            request.Headers.Add("Ocp-Apim-Subscription-Key", options.AzureSpeechKey);
            using var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Azure Speech voice list probe failed");
        }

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
            var region = options.EffectiveSpeechRegion;
            var voice = _speechLanguage == "en"
                ? (string.IsNullOrWhiteSpace(options.AzureSpeechVoice) ? "en-US-Ava:DragonHDLatestNeural" : options.AzureSpeechVoice.Trim())
                : ConversationLanguage.Voice(_speechLanguage);
            var locale = ConversationLanguage.Locale(_speechLanguage);
            var styled = await PostAzureSpeechAsync(region, options.AzureSpeechKey, SpokenSalesText.ToSsml(text, voice, friendlyStyle: _speechLanguage == "en", locale), ct);
            if (styled is not null)
            {
                return styled;
            }

            return await PostAzureSpeechAsync(region, options.AzureSpeechKey, SpokenSalesText.ToSsml(text, voice, friendlyStyle: false, locale), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Azure Speech TTS failed");
            return null;
        }
    }

    private async Task<SpeechAudio?> PostAzureSpeechAsync(string region, string key, string ssml, CancellationToken ct)
    {
        var client = httpClientFactory.CreateClient(nameof(AzureFoundrySpeechService));
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://{region}.tts.speech.microsoft.com/cognitiveservices/v1");
        request.Headers.Add("Ocp-Apim-Subscription-Key", key);
        request.Headers.Add("X-Microsoft-OutputFormat", "audio-24khz-48kbitrate-mono-mp3");
        request.Headers.Add("User-Agent", "SalesBasic");
        request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");
        using var response = await client.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        return bytes.Length < 200 ? null : new SpeechAudio { Bytes = bytes, ContentType = "audio/mpeg" };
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

}
