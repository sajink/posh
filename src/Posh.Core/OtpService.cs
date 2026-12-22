using System.Security.Cryptography;
using System.Text;

namespace Posh.Core;

public sealed record OtpLimits
{
    public TimeSpan ValidFor { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan ResendAfter { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>Wrong tries before the code stops working.</summary>
    public int Tries { get; init; } = 5;
    public int PerPhonePerHour { get; init; } = 5;
    /// <summary>High enough for an office behind one address.</summary>
    public int PerAddressPerHour { get; init; } = 60;
    /// <summary>Caps what the SMS bill can reach.</summary>
    public int PerDay { get; init; } = 1000;
}

public enum OtpSend { Sent, TooSoon, TooMany, Failed }
public enum OtpCheck { Ok, Wrong, Expired, TooManyTries }

/// <summary>
/// One-time codes, kept in memory: a restart only means asking for a new code. Each code works once, for one number,
/// and a new code replaces the one before it. Every SMS sent counts towards the limits, delivered or not.
/// </summary>
public sealed class OtpService(ISmsSender sms, TimeProvider time, OtpLimits limits)
{
    private sealed class Code(string value, DateTimeOffset sentAt)
    {
        public string Value => value;
        public DateTimeOffset SentAt => sentAt;
        public int Wrong;
    }
    private readonly record struct Sent(DateTimeOffset At, string Phone, string Address);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Code> _codes = [];
    private readonly Queue<Sent> _sent = new(); // the last 24 hours, never longer than PerDay

    public OtpLimits Limits => limits;

    public async Task<OtpSend> SendAsync(string phone, string address)
    {
        Code code;
        lock (_lock)
        {
            var now = time.GetUtcNow();
            while (_sent.TryPeek(out var old) && old.At <= now.AddDays(-1)) _sent.Dequeue();
            foreach (var p in _codes.Where(c => c.Value.SentAt + limits.ValidFor <= now).Select(c => c.Key).ToList()) _codes.Remove(p);

            if (_codes.TryGetValue(phone, out var last) && last.SentAt + limits.ResendAfter > now) return OtpSend.TooSoon;
            var hour = now.AddHours(-1);
            if (_sent.Count >= limits.PerDay
                || _sent.Count(s => s.At > hour && s.Phone == phone) >= limits.PerPhonePerHour
                || _sent.Count(s => s.At > hour && s.Address == address) >= limits.PerAddressPerHour) return OtpSend.TooMany;

            code = new Code(RandomNumberGenerator.GetInt32(1_000_000).ToString("D6"), now);
            _codes[phone] = code;
            _sent.Enqueue(new Sent(now, phone, address));
        }
        // Not cancelled with the request: once it may have gone out, the code has to stay valid.
        if (await sms.SendAsync(phone, code.Value)) return OtpSend.Sent;
        lock (_lock)
            if (_codes.TryGetValue(phone, out var c) && ReferenceEquals(c, code)) _codes.Remove(phone);
        return OtpSend.Failed;
    }

    public OtpCheck Check(string phone, string? value)
    {
        lock (_lock)
        {
            if (!_codes.TryGetValue(phone, out var code) || code.SentAt + limits.ValidFor <= time.GetUtcNow()) return OtpCheck.Expired;
            if (code.Wrong >= limits.Tries) return OtpCheck.TooManyTries;
            if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value ?? ""), Encoding.UTF8.GetBytes(code.Value)))
            {
                _codes.Remove(phone);
                return OtpCheck.Ok;
            }
            return ++code.Wrong >= limits.Tries ? OtpCheck.TooManyTries : OtpCheck.Wrong;
        }
    }
}
