using Kazo.Jarvis.Adapters.Settings;
using Kazo.Jarvis.Features.Mobile.Pairing;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Settings;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Kazo.Jarvis.Tests.Unit.Adapters.Secrets;
using Microsoft.Extensions.Time.Testing;

namespace Kazo.Jarvis.Tests.Unit.Features.Mobile;

/// <summary>
/// The paired phones and the pairing by one-time code (work item stage4/2-pairing; US4.2, US4.3): the PC keeps only a
/// hash of each token, a code opens one pairing, and a revoked phone opens nothing.
/// </summary>
[TestFixture]
public sealed class PhonePairingTests
{
    private TemporaryFolder folder = null!;
    private ISettingsStore settings = null!;
    private FakeVault vault = null!;
    private FakeTimeProvider time = null!;
    private PhoneRegistry registry = null!;
    private PhonePairing pairing = null!;

    [SetUp]
    public void SetUp()
    {
        folder = new TemporaryFolder();
        settings = new JsonFileSettingsStore(folder.Paths, [], TimeProvider.System);
        vault = new FakeVault();
        time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
        registry = new PhoneRegistry(settings, vault, time);
        pairing = new PhonePairing(registry, time);
    }

    [TearDown]
    public void TearDown() => folder.Dispose();

    [Test]
    public async Task A_paired_phone_is_found_by_its_token_and_the_PC_keeps_only_its_hash()
    {
        var token = await registry.AddAsync("Pixel de Benoit");

        var found = await registry.FindAsync(token);

        Assert.That(found?.Name, Is.EqualTo("Pixel de Benoit"));
        Assert.That(registry.Phones.Single().PairedAt, Is.EqualTo(time.GetUtcNow()));
        Assert.That(vault.Secrets.Values, Has.None.Contains(token), "The token itself is never kept on the PC.");
        Assert.That(await registry.FindAsync(token + "x"), Is.Null);
        Assert.That(await registry.FindAsync(null), Is.Null);
    }

    [Test]
    public async Task A_new_registry_finds_the_phones_paired_before_a_restart()
    {
        var token = await registry.AddAsync("Pixel");

        var restarted = new PhoneRegistry(settings, vault, time);

        Assert.That((await restarted.FindAsync(token))?.Name, Is.EqualTo("Pixel"));
    }

    [Test]
    public async Task A_revoked_phone_opens_nothing_and_its_links_are_told()
    {
        var token = await registry.AddAsync("Pixel");
        var id = registry.Phones.Single().Id;
        string? revoked = null;
        registry.Revoked += phone => revoked = phone;

        Assert.That(await registry.RevokeAsync(id), Is.True);

        Assert.That(revoked, Is.EqualTo(id));
        Assert.That(await registry.FindAsync(token), Is.Null);
        Assert.That(registry.Phones, Is.Empty);
        Assert.That(vault.Secrets, Is.Empty);
    }

    [Test]
    public async Task The_code_in_force_pairs_one_phone_once()
    {
        var code = pairing.Start();

        var first = await pairing.PairAsync(new PairingRequest(code.Digits, "Pixel"));
        var second = await pairing.PairAsync(new PairingRequest(code.Digits, "Autre"));

        Assert.That(code.Digits, Has.Length.EqualTo(PhonePairing.CodeLength).And.Match("^[0-9]+$"));
        Assert.That(first.Token, Is.Not.Null);
        Assert.That((await registry.FindAsync(first.Token))?.Name, Is.EqualTo("Pixel"));
        Assert.That(second.Refusal, Is.EqualTo(PairingRefusal.NoCode));
        Assert.That(registry.Phones, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Without_a_code_or_after_it_expired_no_phone_is_paired()
    {
        Assert.That((await pairing.PairAsync(new PairingRequest("123456", "Pixel"))).Refusal, Is.EqualTo(PairingRefusal.NoCode));

        var code = pairing.Start();
        time.Advance(PhonePairing.Validity);

        Assert.That((await pairing.PairAsync(new PairingRequest(code.Digits, "Pixel"))).Refusal, Is.EqualTo(PairingRefusal.NoCode));
        Assert.That(pairing.Current, Is.Null);
        Assert.That(registry.Phones, Is.Empty);
    }

    [Test]
    public async Task The_code_dies_after_too_many_wrong_attempts()
    {
        var code = pairing.Start();
        var wrong = code.Digits == "000000" ? "111111" : "000000";

        for (var attempt = 0; attempt < PhonePairing.MostAttempts; attempt++)
        {
            Assert.That((await pairing.PairAsync(new PairingRequest(wrong, "Pixel"))).Refusal, Is.EqualTo(PairingRefusal.WrongCode));
        }

        Assert.That((await pairing.PairAsync(new PairingRequest(code.Digits, "Pixel"))).Refusal, Is.EqualTo(PairingRefusal.NoCode));
        Assert.That(registry.Phones, Is.Empty);
    }

    [Test]
    public async Task An_incomplete_request_is_refused()
    {
        pairing.Start();

        Assert.That((await pairing.PairAsync(null)).Refusal, Is.EqualTo(PairingRefusal.Incomplete));
        Assert.That((await pairing.PairAsync(new PairingRequest(" ", "Pixel"))).Refusal, Is.EqualTo(PairingRefusal.Incomplete));
        Assert.That((await pairing.PairAsync(new PairingRequest("123456", ""))).Refusal, Is.EqualTo(PairingRefusal.Incomplete));
    }

    [Test]
    public void The_code_QR_carries_the_addresses_the_code_and_the_fingerprint()
    {
        var invitation = new PairingInvitation([new Uri("https://192.168.1.20:47822"), new Uri("https://100.101.102.103:47822")], "042137", "AB12");

        var text = PhonePairingContract.QrText(invitation);

        Assert.That(text, Does.StartWith(PhonePairingContract.QrPrefix));
        Assert.That(PhonePairingContract.TryReadQr(text, out var read), Is.True);
        Assert.That(read!.Addresses, Is.EqualTo(invitation.Addresses));
        Assert.That(read.Code, Is.EqualTo("042137"));
        Assert.That(read.Fingerprint, Is.EqualTo("AB12"));
        Assert.That(PhonePairingContract.TryReadQr("https://example.com", out _), Is.False);
        Assert.That(PhonePairingContract.TryReadQr(PhonePairingContract.QrPrefix + "{", out _), Is.False);
    }
}
