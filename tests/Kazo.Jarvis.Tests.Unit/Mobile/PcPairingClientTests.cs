using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Mobile.UI.Mobile.Pairing;

namespace Kazo.Jarvis.Tests.Unit.Mobile;

/// <summary>The address of the PC typed on the phone (work item stage4/2-pairing; US4.2).</summary>
[TestFixture]
public sealed class PcPairingClientTests
{
    [TestCase("192.168.1.20", "https://192.168.1.20:47822/")]
    [TestCase(" 192.168.1.20:5000 ", "https://192.168.1.20:5000/")]
    [TestCase("192.168.1.20:443", "https://192.168.1.20/")]
    [TestCase("http://localhost:5180", "http://localhost:5180/")]
    [TestCase("https://pc.tail1234.ts.net", "https://pc.tail1234.ts.net:47822/")]
    [TestCase("[fd7a:115c:a1e0::1]:47822", "https://[fd7a:115c:a1e0::1]:47822/")]
    public void A_typed_address_gets_https_and_the_port_of_Jarvis_by_default(string typed, string expected)
    {
        Assert.That(PcPairingClient.TryReadAddress(typed, out var address), Is.True);
        Assert.That(address.ToString(), Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("ftp://192.168.1.20")]
    [TestCase("not an address")]
    public void What_is_not_an_address_is_refused(string typed)
    {
        Assert.That(PcPairingClient.TryReadAddress(typed, out _), Is.False);
    }

    [Test]
    public void The_default_port_is_the_one_of_the_PC_server()
    {
        Assert.That(PhoneServerOptions.DefaultPort, Is.EqualTo(47822));
    }
}
