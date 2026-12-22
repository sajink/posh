using System.Text;
using Microsoft.Extensions.Logging;

namespace Posh.Core;

public interface ISmsSender
{
    /// <summary>Texts the code to a 10-digit Indian mobile number. False when the provider didn't accept it; never throws.</summary>
    Task<bool> SendAsync(string phone, string code);
}

/// <summary>
/// The request that makes an SMS provider send a code. {phone} (10 digits) and {code} are filled in wherever they appear
/// in Url and Body. SuccessText, when set, must be in the reply: some providers answer 200 for a refused message.
/// </summary>
public sealed record SmsOptions
{
    /// <summary>With an API key and no Url, codes go through SMSIndiaHub, from Sender, with Message as registered on DLT.</summary>
    public string ApiKey { get; init; } = "";
    public string Sender { get; init; } = "";
    public string Message { get; init; } = "";

    public string Url { get; init; } = "";
    public string Method { get; init; } = "POST";
    public string Body { get; init; } = "";
    public string ContentType { get; init; } = "application/json";
    public string SuccessText { get; init; } = "";
    public Dictionary<string, string> Headers { get; init; } = [];

    /// <summary>The options with SMSIndiaHub's request filled in, unless another provider is set up in Url.</summary>
    public SmsOptions Resolve()
    {
        if (Url.Length > 0 || ApiKey.Length == 0) return this;
        if (Sender.Length == 0 || !Message.Contains("{code}"))
            throw new InvalidOperationException("Sms:ApiKey needs Sms:Sender and Sms:Message too. The message must be your DLT template, with {code} for the code.");
        var message = Uri.EscapeDataString(Message).Replace("%7Bcode%7D", "{code}");
        return this with
        {
            Method = "GET",
            Url = $"https://cloud.smsindiahub.in/vendorsms/pushsms.aspx?APIKey={Uri.EscapeDataString(ApiKey)}&msisdn=91{{phone}}&sid={Uri.EscapeDataString(Sender)}&msg={message}&fl=0&gwid=2",
            Body = "",
            SuccessText = "\"ErrorCode\":\"000\"", // it answers 200 for a refused message too
        };
    }

    public void Validate()
    {
        if (!Uri.TryCreate(Fill(Url, "9000000000", "000000"), UriKind.Absolute, out var u) || u.Scheme != "https")
            throw new InvalidOperationException("Sms:Url must be an https address.");
        foreach (var part in (string[])["{phone}", "{code}"])
            if (!Url.Contains(part) && !Body.Contains(part)) throw new InvalidOperationException($"{part} is missing from Sms:Url and Sms:Body.");
    }

    /// <summary>Both values are only digits, so they need no escaping in a URL, a form or JSON.</summary>
    public static string Fill(string s, string phone, string code) => s.Replace("{phone}", phone).Replace("{code}", code);
}

/// <summary>Sends through any provider with an HTTP API, set up in configuration. Codes and keys are never logged.</summary>
public sealed class HttpSmsSender(HttpClient http, SmsOptions options, ILogger<HttpSmsSender> log) : ISmsSender
{
    public async Task<bool> SendAsync(string phone, string code)
    {
        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(options.Method), SmsOptions.Fill(options.Url, phone, code));
            if (options.Body.Length > 0) request.Content = new StringContent(SmsOptions.Fill(options.Body, phone, code), Encoding.UTF8, options.ContentType);
            foreach (var (name, value) in options.Headers) request.Headers.TryAddWithoutValidation(name, value);
            using var response = await http.SendAsync(request);
            var reply = await response.Content.ReadAsStringAsync();
            if (response.IsSuccessStatusCode && reply.Contains(options.SuccessText, StringComparison.OrdinalIgnoreCase)) return true;
            log.LogError("The SMS provider refused a code: {Status} {Reply}", (int)response.StatusCode,
                (reply.Length > 300 ? reply[..300] : reply).Replace(code, "******"));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            // Only the kind of failure: the message can hold the address, which can hold the code or a key.
            log.LogError("Couldn't reach the SMS provider: {Error}", e is HttpRequestException h ? h.HttpRequestError.ToString() : "timed out");
        }
        return false;
    }
}

/// <summary>Development only: writes the code to the console instead of texting it.</summary>
public sealed class ConsoleSmsSender(ILogger<ConsoleSmsSender> log) : ISmsSender
{
    public Task<bool> SendAsync(string phone, string code)
    {
        log.LogWarning("No SMS provider is set up. The code for {Phone} is {Code}", phone, code);
        return Task.FromResult(true);
    }
}
