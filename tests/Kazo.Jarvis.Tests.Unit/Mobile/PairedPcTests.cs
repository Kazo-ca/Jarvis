using Kazo.Jarvis.Mobile.UI.Mobile.Native;

namespace Kazo.Jarvis.Tests.Unit.Mobile;

/// <summary>The addresses of the paired PC (US4.11): kept in order, without repeats, with a limit, never all removed.</summary>
[TestFixture]
public sealed class PairedPcTests
{
    private static readonly Uri Home = new("https://192.168.1.20:47822");
    private static readonly Uri Vpn = new("https://100.101.102.103:47822");
    private static readonly Uri Name = new("https://pc.tailnet.ts.net:47822");

    private static PairedPc Pc => new(Home, "token", "ab", "Bureau");

    [Test]
    public void The_addresses_start_with_the_first_one_and_have_no_repeats()
    {
        var pc = Pc with { Others = [Vpn, Home, Vpn] };

        Assert.That(pc.Addresses, Is.EqualTo(new[] { Home, Vpn }));
    }

    [Test]
    public void New_addresses_go_after_the_known_ones()
    {
        var pc = (Pc with { Others = [Vpn] }).With([Home, Name]);

        Assert.That(pc.Addresses, Is.EqualTo(new[] { Home, Vpn, Name }));
    }

    [Test]
    public void Nothing_new_gives_the_same_PC()
    {
        var pc = Pc with { Others = [Vpn] };

        Assert.That(pc.With([Vpn, Home]), Is.SameAs(pc));
    }

    [Test]
    public void At_most_eight_addresses_are_kept()
    {
        var many = Enumerable.Range(1, 20).Select(i => new Uri($"https://10.0.0.{i}:47822")).ToArray();

        Assert.That(Pc.With(many).Addresses, Has.Count.EqualTo(PairedPc.MostAddresses));
    }

    [Test]
    public void Removing_the_first_address_makes_the_next_one_first_but_the_last_one_stays()
    {
        var pc = (Pc with { Others = [Vpn] }).Without(Home);

        Assert.That(pc.Addresses, Is.EqualTo(new[] { Vpn }));
        Assert.That(pc.Without(Vpn).Addresses, Is.EqualTo(new[] { Vpn }));
    }

    [Test]
    public void An_old_saved_PC_without_other_addresses_reads_back()
    {
        var json = """{"address":"https://192.168.1.20:47822","token":"t","fingerprint":null,"name":"Bureau"}""";

        var pc = System.Text.Json.JsonSerializer.Deserialize<PairedPc>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

        Assert.That(pc.Addresses, Is.EqualTo(new[] { Home }));
        var back = System.Text.Json.JsonSerializer.Deserialize<PairedPc>(
            System.Text.Json.JsonSerializer.Serialize(pc with { Others = [Vpn] }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.That(back.Addresses, Is.EqualTo(new[] { Home, Vpn }));
    }
}
