using System.Net;
using Microsoft.Extensions.Logging;
using Posh.Core;

namespace Posh.Tests;

public class OtpTests
{
    private const string A = "9845012345", B = "9900011111";

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 22, 4, 30, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Inbox : ISmsSender
    {
        public readonly List<(string Phone, string Code)> Messages = [];
        public bool Works = true;
        public Task<bool> SendAsync(string phone, string code) { Messages.Add((phone, code)); return Task.FromResult(Works); }
        public string Last => Messages[^1].Code;
        public string WrongCode => Last == "123456" ? "654321" : "123456";
    }

    private readonly Clock _clock = new();
    private readonly Inbox _inbox = new();
    private OtpService Service(OtpLimits? limits = null) => new(_inbox, _clock, limits ?? new OtpLimits());

    [Fact]
    public async Task The_code_works_once_and_only_for_its_number()
    {
        var otp = Service();
        Assert.Equal(OtpSend.Sent, await otp.SendAsync(A, "ip"));
        Assert.Matches("^[0-9]{6}$", _inbox.Last);
        Assert.Equal(OtpCheck.Expired, otp.Check(B, _inbox.Last));
        Assert.Equal(OtpCheck.Ok, otp.Check(A, _inbox.Last));
        Assert.Equal(OtpCheck.Expired, otp.Check(A, _inbox.Last));
    }

    [Fact]
    public async Task The_right_code_is_refused_after_five_wrong_tries()
    {
        var otp = Service();
        await otp.SendAsync(A, "ip");
        for (var i = 0; i < 4; i++) Assert.Equal(OtpCheck.Wrong, otp.Check(A, _inbox.WrongCode));
        Assert.Equal(OtpCheck.TooManyTries, otp.Check(A, null));
        Assert.Equal(OtpCheck.TooManyTries, otp.Check(A, _inbox.Last));
    }

    [Fact]
    public async Task A_code_expires_and_a_new_one_replaces_the_old()
    {
        var otp = Service();
        await otp.SendAsync(A, "ip");
        var first = _inbox.Last;
        Assert.Equal(OtpSend.TooSoon, await otp.SendAsync(A, "ip"));
        _clock.Now += TimeSpan.FromSeconds(30);
        Assert.Equal(OtpSend.Sent, await otp.SendAsync(A, "ip"));
        if (first != _inbox.Last) Assert.Equal(OtpCheck.Wrong, otp.Check(A, first));
        _clock.Now += TimeSpan.FromMinutes(5);
        Assert.Equal(OtpCheck.Expired, otp.Check(A, _inbox.Last));
    }

    [Fact]
    public async Task Limits_hold_per_number_per_address_and_per_day()
    {
        var otp = Service(new OtpLimits { PerPhonePerHour = 2, PerAddressPerHour = 3, PerDay = 4, ResendAfter = TimeSpan.Zero });
        Assert.Equal(OtpSend.Sent, await otp.SendAsync(A, "x"));
        Assert.Equal(OtpSend.Sent, await otp.SendAsync(A, "x"));
        Assert.Equal(OtpSend.TooMany, await otp.SendAsync(A, "y"));
        Assert.Equal(OtpSend.Sent, await otp.SendAsync(B, "x"));
        Assert.Equal(OtpSend.TooMany, await otp.SendAsync("9811122233", "x"));
        Assert.Equal(OtpSend.Sent, await otp.SendAsync("9811122233", "y"));
        _clock.Now += TimeSpan.FromHours(2);
        Assert.Equal(OtpSend.TooMany, await otp.SendAsync(A, "z")); // the day's limit
        _clock.Now += TimeSpan.FromHours(23);
        Assert.Equal(OtpSend.Sent, await otp.SendAsync(A, "z"));
        Assert.Equal(5, _inbox.Messages.Count);
    }

    [Fact]
    public async Task A_message_that_failed_can_be_retried_at_once_but_still_counts()
    {
        var otp = Service(new OtpLimits { PerPhonePerHour = 2 });
        _inbox.Works = false;
        Assert.Equal(OtpSend.Failed, await otp.SendAsync(A, "ip"));
        Assert.Equal(OtpCheck.Expired, otp.Check(A, _inbox.Last));
        Assert.Equal(OtpSend.Failed, await otp.SendAsync(A, "ip"));
        Assert.Equal(OtpSend.TooMany, await otp.SendAsync(A, "ip"));
    }
}

public class SmsTests
{
    private sealed class Provider(HttpStatusCode status, string reply) : HttpMessageHandler
    {
        public string Seen = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Seen = $"{r.Method} {r.RequestUri} key={string.Join("", r.Headers.GetValues("authkey"))} {r.Content?.Headers.ContentType?.MediaType} {(r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct))}";
            return new HttpResponseMessage(status) { Content = new StringContent(reply) };
        }
    }

    private sealed class TestLog : ILogger<HttpSmsSender>
    {
        public string Text = "";
        public IDisposable? BeginScope<T>(T state) where T : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<T>(LogLevel level, EventId id, T state, Exception? e, Func<T, Exception?, string> format) => Text += format(state, e);
    }

    private static readonly SmsOptions Options = new()
    {
        Url = "https://sms.example/send?to=91{phone}", Body = "{\"otp\":\"{code}\"}", SuccessText = "\"success\"", Headers = { ["authkey"] = "k1" },
    };

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"type\":\"success\"}", true)]
    [InlineData(HttpStatusCode.OK, "{\"type\":\"error\",\"otp\":\"048213\"}", false)] // refused with a 200
    [InlineData(HttpStatusCode.Unauthorized, "{\"type\":\"success\"}", false)]
    public async Task Sends_the_configured_request_and_reads_the_reply(HttpStatusCode status, string reply, bool sent)
    {
        var provider = new Provider(status, reply);
        var log = new TestLog();
        Assert.Equal(sent, await new HttpSmsSender(new HttpClient(provider), Options, log).SendAsync("9845012345", "048213"));
        Assert.Equal("POST https://sms.example/send?to=919845012345 key=k1 application/json {\"otp\":\"048213\"}", provider.Seen);
        Assert.Equal(sent, log.Text.Length == 0);
        Assert.DoesNotContain("048213", log.Text);
    }

    [Theory]
    [InlineData("{\"ErrorCode\":\"000\",\"ErrorMessage\":\"Success\"}", true)]
    [InlineData("{\"ErrorCode\":\"006\",\"ErrorMessage\":\"Invalid template text\"}", false)]
    public async Task An_api_key_alone_sends_through_SMSIndiaHub(string reply, bool sent)
    {
        var options = new SmsOptions { ApiKey = "k+1", Sender = "ABCDEF", Message = "{code} is your code. Welcome & thanks" }.Resolve();
        options.Validate();
        Uri? seen = null;
        var http = new HttpClient(new Handler(r => { seen = r.RequestUri; Assert.Equal(HttpMethod.Get, r.Method); return reply; }));
        var log = new TestLog();
        Assert.Equal(sent, await new HttpSmsSender(http, options, log).SendAsync("9845012345", "048213"));
        Assert.Equal("https://cloud.smsindiahub.in/vendorsms/pushsms.aspx?APIKey=k%2B1&msisdn=919845012345&sid=ABCDEF&msg=048213%20is%20your%20code.%20Welcome%20%26%20thanks&fl=0&gwid=2", seen!.AbsoluteUri);
        Assert.DoesNotContain("k%2B1", log.Text);
    }

    [Fact]
    public void An_api_key_without_a_sender_or_message_is_refused_and_another_provider_is_left_alone()
    {
        Assert.Throws<InvalidOperationException>(() => new SmsOptions { ApiKey = "k" }.Resolve());
        Assert.Throws<InvalidOperationException>(() => new SmsOptions { ApiKey = "k", Sender = "ABCDEF", Message = "no code" }.Resolve());
        Assert.Same(Options, Options.Resolve());
        Assert.Equal("", new SmsOptions { Sender = "ABCDEF", Message = "{code}" }.Resolve().Url);
    }

    private sealed class Handler(Func<HttpRequestMessage, string> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply(r)) });
    }

    [Fact]
    public void Settings_that_could_not_work_are_refused()
    {
        Options.Validate();
        Assert.Throws<InvalidOperationException>(() => (Options with { Url = "http://sms.example/{phone}" }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Options with { Body = "{}" }).Validate());
    }
}
