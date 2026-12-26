// The free brain: a model running on this PC, reached through Ollama's local API.
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace GamerDeck.Ai;

public record LocalModel(string Name, string Label);

public sealed class Local
{
    private const string Server = "http://127.0.0.1:11434";

    public static readonly LocalModel[] Models =
    {
        new("gemma4:e2b", "Gemma 4 E2B: smallest, try this first (about 5 to 8 GB)"),
        new("gemma4:e4b", "Gemma 4 E4B: smarter (about 7 to 10 GB)"),
        new("gemma4:12b", "Gemma 4 12B: for a strong graphics card (about 8 GB)"),
    };

    // The first answer has to load the model, which can take minutes on a slow PC.
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly HttpClient _download = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly List<(string Role, string Text)> _history = new();

    public async Task<Reply> AskAsync(string model, string game, string question, byte[]? picture)
    {
        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = Shared.Prompt(game, false, 60) }
        };
        foreach (var (role, text) in _history)
            messages.Add(new JsonObject { ["role"] = role, ["content"] = text });
        var user = new JsonObject { ["role"] = "user", ["content"] = question };
        if (picture is not null) user["images"] = new JsonArray { Convert.ToBase64String(picture) };
        messages.Add(user);

        var answer = new StringBuilder();
        for (int round = 0; round < 4; round++)
        {
            var message = (await ChatAsync(model, messages))["message"]!;
            answer.Append((string?)message["content"]);
            if (message["tool_calls"] is not JsonArray calls || calls.Count == 0) break;

            messages.Add(message.DeepClone());
            foreach (var call in calls)
            {
                var name = (string?)call?["function"]?["name"];
                var note = call?["function"]?["arguments"]?["text"]?.ToString();
                messages.Add(new JsonObject
                {
                    ["role"] = "tool", ["tool_name"] = name,
                    ["content"] = Shared.SaveNote(game, name, note, picture)
                });
            }
        }

        var spoken = answer.ToString().Trim();
        if (spoken.Length == 0) spoken = "I didn't get an answer. Try asking again.";
        _history.Add(("user", question));
        _history.Add(("assistant", spoken));
        while (_history.Count > 8) _history.RemoveRange(0, 2);
        return new Reply(spoken, 0);
    }

    private async Task<JsonNode> ChatAsync(string model, JsonArray messages)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = messages.DeepClone(),
            ["stream"] = false,
            ["think"] = false,
            ["keep_alive"] = "5m", // frees the memory again when you stop chatting
            ["options"] = new JsonObject { ["num_ctx"] = 8192 },
            ["tools"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = "save_note",
                        ["description"] = "Save a short note about this game for later.",
                        ["parameters"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject { ["text"] = new JsonObject { ["type"] = "string" } },
                            ["required"] = new JsonArray { "text" }
                        }
                    }
                }
            }
        };

        using var response = await Reach(() => _http.PostAsync(Server + "/api/chat", Json(body)));
        var json = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(Why(json, (int)response.StatusCode));
        return JsonNode.Parse(json)!;
    }

    public async Task<bool> IsRunningAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var response = await _http.GetAsync(Server + "/api/version", timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return false; }
    }

    /// <summary>Turns speech into text on this PC. Needs the E2B model, the one that can hear.</summary>
    public async Task<string> TranscribeAsync(byte[] wav)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("gemma4:e2b"), "model" },
            { new StringContent("en"), "language" },
            { new ByteArrayContent(wav), "file", "speech.wav" }
        };
        using var response = await Reach(() => _http.PostAsync(Server + "/v1/audio/transcriptions", form));
        var json = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            string? why = null;
            try { why = JsonNode.Parse(json)?["error"] is JsonObject error ? (string?)error["message"] : null; }
            catch (System.Text.Json.JsonException) { }
            if (why?.Contains("not found") == true)
                why = "Hearing needs Gemma 4 E2B. Pick it on the SETUP tab and press Download model.";
            throw new InvalidOperationException(why ?? $"Ollama error {(int)response.StatusCode}. Updating Ollama may help.");
        }
        return ((string?)JsonNode.Parse(json)?["text"])?.Trim() ?? "";
    }

    /// <summary>Downloads a model, reporting progress as it goes.</summary>
    public async Task DownloadAsync(string model, IProgress<string> progress)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Server + "/api/pull")
        {
            Content = Json(new JsonObject { ["model"] = model, ["stream"] = true })
        };
        using var response = await Reach(() => _download.SendAsync(request, HttpCompletionOption.ResponseHeadersRead));
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(Why(await response.Content.ReadAsStringAsync(), (int)response.StatusCode));

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        bool done = false;
        while (await reader.ReadLineAsync() is { } line)
        {
            if (line.Length == 0) continue;
            var step = JsonNode.Parse(line)!;
            if ((string?)step["error"] is { } error) throw new InvalidOperationException(error);
            var status = (string?)step["status"] ?? "";
            if (status == "success") done = true;
            double total = (double?)step["total"] ?? 0, completed = (double?)step["completed"] ?? 0;
            progress.Report(total > 0 ? $"Downloading: {completed / total:P0} of {total / 1e9:0.0} GB" : status);
        }
        if (!done) throw new InvalidOperationException("The download stopped early. Press Download to carry on.");
    }

    private static async Task<HttpResponseMessage> Reach(Func<Task<HttpResponseMessage>> send)
    {
        try { return await send(); }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("Ollama isn't running. Install it (SETUP tab) or open it, then try again.");
        }
    }

    private static StringContent Json(JsonNode body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    private static string Why(string json, int status)
    {
        try
        {
            if ((string?)JsonNode.Parse(json)?["error"] is { } error)
                return error.Contains("not found") ? "That model isn't downloaded yet. Use Download on the SETUP tab." : error;
        }
        catch (System.Text.Json.JsonException) { }
        return $"Ollama error {status}";
    }
}
