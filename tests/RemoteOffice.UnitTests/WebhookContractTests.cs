using RemoteOffice.Connectors.Webhooks;

namespace RemoteOffice.UnitTests;

/// <summary>The signature value given to Unifyri in docs/UNIFYRI_INTEGRATION.md §1; both sides must produce it.</summary>
public class WebhookContractTests
{
    [Fact]
    public void The_documented_test_vector_matches_the_office()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1700000000);
        const string expected = "t=1700000000,v1=8cb2c3355fca388e9ac2caec004f4d5d7045d74937ab5faad61dc11682247a9f";
        Assert.Equal(expected, WebhookSignature.Sign("test-secret", """{"a":1}""", at));
        Assert.True(WebhookSignature.Verify("test-secret", """{"a":1}""", expected, at.AddMinutes(4)));
        Assert.False(WebhookSignature.Verify("test-secret", """{"a":1}""", expected, at.AddMinutes(6)));
    }
}
