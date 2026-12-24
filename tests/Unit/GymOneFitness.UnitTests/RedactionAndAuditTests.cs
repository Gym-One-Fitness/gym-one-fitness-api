using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GymOneFitness.Infrastructure.Tests;

public sealed class RedactionAndAuditTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 24, 9, 30, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("AccessToken", true)]
    [InlineData("refresh_token", true)]
    [InlineData("Password", true)]
    [InlineData("ClientSecret", true)]
    [InlineData("AuthorizationCode", true)]
    [InlineData("CodeVerifier", true)]
    [InlineData("CodeChallenge", true)]
    [InlineData("Code", true)]
    [InlineData("QrCode", true)]
    [InlineData("HealthValue", true)]
    [InlineData("MessageContent", true)]
    [InlineData("payload", true)]
    [InlineData("ApiKey", true)]
    [InlineData("RecoveryCode", true)]
    [InlineData("Otp", true)]
    [InlineData("Pin", true)]
    [InlineData("Passcode", true)]
    [InlineData("SessionId", true)]
    [InlineData("AccountId", false)]
    [InlineData("StatusCode", false)]
    [InlineData("Path", false)]
    [InlineData("TraceId", false)]
    [InlineData("Action", false)]
    public void IdentifiesSensitiveFieldsWithoutRedactingOrdinaryReferences(string key, bool expected)
    {
        Assert.Equal(expected, SensitiveDataRedactor.IsSensitiveKey(key));
    }

    [Fact]
    public void RedactsBearerTokensJwtsAndSensitiveKeyValueText()
    {
        const string jwt = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJmaWN0aW9uYWwifQ.signature";
        var value = $"""
            Authorization: Bearer fictional-bearer-token
            token=fictional-query-token&qr=fictional-qr-value&health=120/80
            message="private fictional message"
            jwt={jwt}
            """;

        var redacted = SensitiveDataRedactor.Redact(value);

        Assert.DoesNotContain("fictional-bearer-token", redacted);
        Assert.DoesNotContain("fictional-query-token", redacted);
        Assert.DoesNotContain("fictional-qr-value", redacted);
        Assert.DoesNotContain("120/80", redacted);
        Assert.DoesNotContain("private fictional message", redacted);
        Assert.DoesNotContain("fictional message", redacted);
        Assert.DoesNotContain(jwt, redacted);
        Assert.Contains(SensitiveDataRedactor.Redacted, redacted);
        Assert.DoesNotContain(SensitiveDataRedactor.Redacted, SensitiveDataRedactor.Redact("Account loaded"));
    }

    [Fact]
    public void RedactsAuthorizationCodesAndPkceSecretsWhileKeepingStatusCodes()
    {
        const string value = """
            {"code":"fictional-auth-code","code_verifier":"fictional-code-verifier","code_challenge":"fictional-code-challenge","AuthorizationCode":"****C1-1","StatusCode":200}
            """;

        var redacted = SensitiveDataRedactor.Redact(value);

        foreach (var secret in new[]
                 {
                     "fictional-auth-code", "fictional-code-verifier", "fictional-code-challenge", "****C1-1"
                 })
        {
            Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal);
        }

        Assert.Contains("\"StatusCode\":200", redacted, StringComparison.Ordinal);
        Assert.Contains("\"code\":\"[REDACTED]\"", redacted, StringComparison.Ordinal);
        Assert.Contains("\"code_verifier\":\"[REDACTED]\"", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void RedactsQuotedCredentialsRecoveryCodesApiKeysAndSessionValues()
    {
        const string quoted = "token = \"fictional quoted spaced token\"";
        Assert.Equal("token = \"[REDACTED]\"", SensitiveDataRedactor.Redact(quoted));
        Assert.Equal("Approved token=[REDACTED]", SensitiveDataRedactor.Redact("Approved token=ABC-123, private note"));

        var values = $"""
            Cookie: .AspNetCore.Session=fictional-session-secret
            recovery_code=ABCD-EFGH-1234&otp=123456&pin=4321&passcode=9999&session_id=sess-123
            api_key="fictional-api-key"&client_secret=fictional-client-secret
            """;
        var redacted = SensitiveDataRedactor.Redact(values);
        foreach (var raw in new[]
                 {
                     "fictional-session-secret", "ABCD-EFGH-1234", "123456", "4321", "9999", "sess-123",
                     "fictional-api-key", "fictional-client-secret"
                 })
        {
            Assert.DoesNotContain(raw, redacted);
        }
    }

    [Fact]
    public void RedactsCamelCasePrefixedAndEscapedJsonSensitiveValuesInFreeText()
    {
        var values = """
            sessionToken=fictional-session-token
            authToken=fictional-auth-token bearerToken=fictional-bearer-token
            dbPassword=fictional-db-password adminPassword=fictional-admin-password mySecret=fictional-my-secret userRecoveryCode=ABCD-EFGH-1234
            {"sessionToken":"fictional-json-session-token","dbPassword":"fictional-json-password"}
            {"password":"a\"b-private"}
            {"message":"say \"hello\" privately"}
            body={"heartRate":120,"note":"private nested note"}
            {"tokens":["fictional-plural-token"]}
            """;

        var redacted = SensitiveDataRedactor.Redact(values);
        foreach (var raw in new[]
                 {
                     "fictional-session-token", "fictional-auth-token", "fictional-bearer-token",
                     "fictional-db-password", "fictional-admin-password", "fictional-my-secret",
                     "ABCD-EFGH-1234", "fictional-json-session-token", "fictional-json-password",
                     "b-private", "hello", "privately", "private nested note", "fictional-plural-token"
                 })
        {
            Assert.DoesNotContain(raw, redacted);
        }

        Assert.Equal("sessionToken=[REDACTED]", SensitiveDataRedactor.Redact("sessionToken=fictional-session-token"));
        Assert.Equal("dbPassword=[REDACTED]", SensitiveDataRedactor.Redact("dbPassword=fictional-db-password"));
        Assert.Equal("""{"sessionToken":"[REDACTED]"}""",
            SensitiveDataRedactor.Redact("""{"sessionToken":"fictional-json-session-token"}"""));
    }

    [Fact]
    public void StructuredLogsCorrelateBackgroundWorkAndRedactSensitiveValues()
    {
        var writer = new StringWriter();
        using var factory = LoggerFactory.Create(builder =>
            builder.SetMinimumLevel(LogLevel.Trace)
                .AddRedactedStructuredLogging(writer, new FixedTimeProvider(FixedNow)));
        var logger = factory.CreateLogger("GymOneFitness.Worker");

        string traceId;
        using (TraceContext.BeginBackgroundOperation(logger, "harmless-outbox", out traceId, "correlation-123"))
        {
            logger.LogInformation(
                "Processed {JobId} with token {AccessToken}, qr {QrCode}, health {HealthValue}, message {MessageContent}",
                "job-1", "fictional-token-123", "fictional-qr-456", "fictional-health-789", "fictional private message");
        }

        string errorTraceId;
        using (TraceContext.BeginBackgroundOperation(logger, "fictional-error", out errorTraceId))
        {
            logger.LogError(
                CaughtException("Request failed token=fictional-exception-token qr=fictional-qr-789 health=180/120"),
                "Unhandled {ExceptionType} for trace {TraceId}",
                "InvalidOperationException", errorTraceId);
        }

        logger.LogWarning("Request failed with Bearer fictional-bearer-token at /account?token=fictional-query-token");

        var lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);

        var first = JsonDocument.Parse(lines[0]).RootElement;
        Assert.Equal("correlation-123", first.GetProperty("traceId").GetString());
        Assert.Equal("job-1", first.GetProperty("fields").GetProperty("JobId").GetString());
        Assert.Equal(SensitiveDataRedactor.Redacted, first.GetProperty("fields").GetProperty("AccessToken").GetString());
        Assert.Equal(SensitiveDataRedactor.Redacted, first.GetProperty("fields").GetProperty("QrCode").GetString());
        Assert.Equal(SensitiveDataRedactor.Redacted, first.GetProperty("fields").GetProperty("HealthValue").GetString());
        Assert.Equal(SensitiveDataRedactor.Redacted, first.GetProperty("fields").GetProperty("MessageContent").GetString());
        Assert.Equal("harmless-outbox", first.GetProperty("scopes").GetProperty("Operation").GetString());
        Assert.Equal(FixedNow.UtcDateTime.ToString("O"), first.GetProperty("timestamp").GetString());

        var second = JsonDocument.Parse(lines[1]).RootElement;
        Assert.Equal("Error", second.GetProperty("level").GetString());
        Assert.Equal("System.InvalidOperationException", second.GetProperty("exception").GetProperty("type").GetString());
        Assert.Contains(nameof(CaughtException), second.GetProperty("exception").GetProperty("stackTrace").GetString());
        Assert.NotEqual(errorTraceId, traceId);

        var output = writer.ToString();
        Assert.DoesNotContain("fictional-token-123", output);
        Assert.DoesNotContain("fictional-qr-456", output);
        Assert.DoesNotContain("fictional-health-789", output);
        Assert.DoesNotContain("fictional private message", output);
        Assert.DoesNotContain("fictional-exception-token", output);
        Assert.DoesNotContain("fictional-qr-789", output);
        Assert.DoesNotContain("180/120", output);
        Assert.DoesNotContain("fictional-bearer-token", output);
        Assert.DoesNotContain("fictional-query-token", output);
    }

    [Fact]
    public void StructuredSensitiveValuesWithSeparatorsAreFullyRedactedFromMessageAndFields()
    {
        var writer = new StringWriter();
        using var factory = LoggerFactory.Create(builder =>
            builder.SetMinimumLevel(LogLevel.Trace)
                .AddRedactedStructuredLogging(writer, new FixedTimeProvider(FixedNow)));
        var logger = factory.CreateLogger("GymOneFitness.Api");

        logger.LogInformation(
            "Request body: {Body}",
            "{\"note\":\"private body note\",\"second\":\"private second field\"}");
        logger.LogInformation("Health: {HealthValue}", "120/80, resting, private note");
        logger.LogInformation("Using {ApiKey} for provider", "fictional-apikey-value");
        logger.LogInformation("Issued {RecoveryCode} to member", "ABCD-EFGH-1234");
        logger.LogInformation("Session {SessionId} with passcode {Passcode} and pin {Pin}",
            "session-id-123", "passcode-456", "7890");

        var lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            foreach (var field in root.GetProperty("fields").EnumerateObject())
            {
                Assert.Equal(SensitiveDataRedactor.Redacted, field.Value.GetString());
            }

            Assert.DoesNotContain("private body note", line);
            Assert.DoesNotContain("private second field", line);
            Assert.DoesNotContain("120/80", line);
            Assert.DoesNotContain("resting, private note", line);
            Assert.DoesNotContain("fictional-apikey-value", line);
            Assert.DoesNotContain("ABCD-EFGH-1234", line);
            Assert.DoesNotContain("session-id-123", line);
            Assert.DoesNotContain("passcode-456", line);
            Assert.DoesNotContain("7890", line);
        }

        using var firstLine = JsonDocument.Parse(lines[0]);
        Assert.Equal("Request body: [REDACTED]", firstLine.RootElement.GetProperty("message").GetString());
        Assert.Equal(SensitiveDataRedactor.Redacted, firstLine.RootElement.GetProperty("fields").GetProperty("Body").GetString());
        using var healthLine = JsonDocument.Parse(lines[1]);
        Assert.Equal("Health: [REDACTED]", healthLine.RootElement.GetProperty("message").GetString());

        logger.LogInformation("Raw {Details}",
            "sessionToken=fictional-free-session-token dbPassword=fictional-free-db-password");
        var lastLine = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1];
        Assert.DoesNotContain("fictional-free-session-token", lastLine);
        Assert.DoesNotContain("fictional-free-db-password", lastLine);
        using var detailsLine = JsonDocument.Parse(lastLine);
        Assert.Equal("Raw sessionToken=[REDACTED]", detailsLine.RootElement.GetProperty("message").GetString());
        Assert.Equal("sessionToken=[REDACTED]", detailsLine.RootElement.GetProperty("fields").GetProperty("Details").GetString());
    }

    [Fact]
    public async Task AuditTrailIsAppendOnlyHashChainedAndRestrictedToAuthorisedReviewers()
    {
        var writer = new StringWriter();
        var services = new ServiceCollection();
        services.AddLogging(builder =>
            builder.SetMinimumLevel(LogLevel.Trace)
                .AddRedactedStructuredLogging(writer, new FixedTimeProvider(FixedNow)));
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedNow));
        services.AddFoundationAuditTrail();
        await using var provider = services.BuildServiceProvider();
        var trail = provider.GetRequiredService<IAuditTrail>();

        var first = await trail.AppendAsync(new AuditWriteRequest(
            "system", "account.read", "account", "fictional-account-1", "allowed",
            "Approved for fictional member token=fictional-audit-token", "trace-1"));
        var second = await trail.AppendAsync(new AuditWriteRequest(
            "fictional-admin", "role.grant", "user", "fictional-user-2", "denied",
            "Reason is kept in the audit record", "trace-2"));

        Assert.Equal(1, first.Sequence);
        Assert.Equal(2, second.Sequence);
        Assert.Equal(FixedNow, first.OccurredAt);
        Assert.Equal("system", first.ActorId);
        Assert.Equal("account.read", first.Action);
        Assert.Equal("account", first.TargetType);
        Assert.Equal("fictional-account-1", first.TargetId);
        Assert.Equal("allowed", first.Outcome);
        Assert.Equal(AuditIntegrity.GenesisHash, first.PreviousHash);
        Assert.Equal(first.Hash, second.PreviousHash);
        Assert.NotEqual(first.Hash, second.Hash);
        Assert.Equal("Approved for fictional member token=[REDACTED]", first.Reason);
        Assert.Contains("token=[REDACTED]", first.Reason);
        Assert.Equal("trace-1", first.TraceId);
        Assert.NotEqual(first.Hash, second.Hash);

        var admin = Principal(authenticated: true, "Administrator", "audit.read");
        var records = await trail.ReadAsync(admin);
        Assert.Equal([first, second], records);
        ((AuditRecord[])records)[0] = second;
        Assert.Equal([first, second], await trail.ReadAsync(admin));

        var customer = Principal(authenticated: true, "Customer", "audit.read");
        var adminWithoutPermission = Principal(authenticated: true, "Administrator");
        var unauthenticated = Principal(authenticated: false, "Administrator", "audit.read");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await trail.ReadAsync(customer));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await trail.ReadAsync(adminWithoutPermission));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await trail.ReadAsync(unauthenticated));

        var report = await trail.VerifyIntegrityAsync();
        Assert.True(report.IsIntact);
        Assert.Empty(report.TamperedSequences);
        Assert.Contains("Audit history read denied", writer.ToString());
        Assert.DoesNotContain("fictional-audit-token", writer.ToString());
        Assert.DoesNotContain("Reason is kept", writer.ToString());

        var auditMethods = typeof(IAuditTrail).GetMethods().Select(method => method.Name).ToArray();
        Assert.DoesNotContain(auditMethods, name =>
            name.Contains("Delete", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Remove", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Update", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Edit", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task TamperingWithAuditHistoryIsDetectedAndAlertsWithoutPrivatePayloads()
    {
        var writer = new StringWriter();
        var services = new ServiceCollection();
        services.AddLogging(builder =>
            builder.SetMinimumLevel(LogLevel.Trace)
                .AddRedactedStructuredLogging(writer, new FixedTimeProvider(FixedNow)));
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(FixedNow));
        services.AddFoundationAuditTrail();
        await using var provider = services.BuildServiceProvider();
        var trail = provider.GetRequiredService<IAuditTrail>();
        await trail.AppendAsync(new AuditWriteRequest(
            "fictional-admin", "membership.adjust", "membership", "fictional-membership-1", "allowed",
            "Fictional reason with token=fictional-private-token", "trace-tamper"));

        var records = await trail.ReadAsync(Principal(authenticated: true, "Administrator", "audit.read"));
        var tampered = records.Select((record, index) =>
            index == 0 ? record with { Outcome = "tampered" } : record).ToArray();
        var report = AuditIntegrity.Verify(tampered, provider.GetRequiredService<IAuditTamperAlerter>());

        Assert.False(report.IsIntact);
        Assert.Equal([1L], report.TamperedSequences);
        var output = writer.ToString();
        Assert.Contains("Audit tamper detected at sequences 1", output);
        Assert.Contains("\"level\":\"Critical\"", output);
        Assert.DoesNotContain("fictional-private-token", output);
        Assert.True((await trail.VerifyIntegrityAsync()).IsIntact);
    }

    private static Exception CaughtException(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }

    private static ClaimsPrincipal Principal(bool authenticated, params string[] values)
    {
        var claims = new List<Claim>();
        foreach (var value in values)
        {
            claims.Add(value == "audit.read"
                ? new Claim("permission", value)
                : new Claim(ClaimTypes.Role, value));
        }

        claims.Add(new Claim(ClaimTypes.NameIdentifier, "fictional-reviewer"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "TestAuth" : null));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
