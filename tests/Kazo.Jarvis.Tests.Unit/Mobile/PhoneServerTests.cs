using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Kazo.Jarvis.Adapters.Settings;
using Kazo.Jarvis.Features.Mobile.Calls;
using Kazo.Jarvis.Features.Mobile.Link;
using Kazo.Jarvis.Features.Mobile.Pairing;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Messages.Permissions;
using Kazo.Jarvis.Kernel.Messages.Phone;
using Kazo.Jarvis.Kernel.Messaging;
using Kazo.Jarvis.Kernel.Permissions;
using Kazo.Jarvis.Kernel.PhoneLink;
using Kazo.Jarvis.Kernel.Settings;
using Kazo.Jarvis.Mobile.Server;
using Kazo.Jarvis.Mobile.UI.Mobile.Diagnostics;
using Kazo.Jarvis.Mobile.UI.Mobile.Link;
using Kazo.Jarvis.Mobile.UI.Mobile.Native;
using Kazo.Jarvis.Mobile.UI.Mobile.Pairing;
using Kazo.Jarvis.Tests.Unit.Adapters;
using Kazo.Jarvis.Tests.Unit.Adapters.Secrets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Kazo.Jarvis.Tests.Unit.Mobile;

/// <summary>
/// The phone server of the Windows host and the phone side of the pairing, end to end on this machine (work item
/// stage4/2-pairing; ADR 0028, section 3): closed by default, HTTPS with a certificate kept in the vault, a pairing
/// that gives a token, and a link that trusts the pinned certificate and no other.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class PhoneServerTests
{
    private TemporaryFolder folder = null!;
    private ISettingsStore settings = null!;
    private FakeVault vault = null!;
    private ServiceProvider services = null!;
    private PhoneServer server = null!;
    private CapturedLogs logs = null!;
    private ILoggerFactory factory = null!;
    private int port;
    private FakeTimeProvider ringClock = null!;
    private OneRequest request = null!;

    [SetUp]
    public void SetUp()
    {
        folder = new TemporaryFolder();
        ringClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        request = new OneRequest();
        settings = new JsonFileSettingsStore(folder.Paths, [], TimeProvider.System);
        vault = new FakeVault();
        logs = new CapturedLogs();
        factory = logs.Factory();
        services = new ServiceCollection()
            .AddSingleton(factory)
            .AddSingleton(typeof(ILogger<>), typeof(Logger<>))
            .AddSingleton(settings)
            .AddSingleton<Kazo.Jarvis.Kernel.Secrets.ISecretVault>(vault)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IMessageBus, SilentBus>()
            .AddSingleton<IAssistantStateReader, IdleState>()
            .AddSingleton<PhoneLinkDesk>()
            .AddSingleton<PhoneVoiceDesk>()
            .AddSingleton<IOpenConfirmations>(_ => request)
            .AddSingleton<PhoneNoticeDesk>()
            .AddSingleton<PhoneRegistry>()
            .AddSingleton<IPairedPhones>(provider => provider.GetRequiredService<PhoneRegistry>())
            .AddSingleton<PhonePairing>()
            .AddSingleton(provider => new PhoneRingDesk(ringClock, provider.GetRequiredService<IMessageBus>(), request, logger: provider.GetRequiredService<ILogger<PhoneRingDesk>>()))
            .AddSingleton(provider => new PhoneCallLog(new Kazo.Jarvis.Adapters.Storage.SqliteDocumentStore(folder.Paths, TimeProvider.System), TimeProvider.System, request, provider.GetRequiredService<IPairedPhones>()))
            .BuildServiceProvider();
        port = FreePort();
        server = new PhoneServer(services, settings, vault, factory.CreateLogger<PhoneServer>(), port);
    }

    [TearDown]
    public async Task TearDown()
    {
        await server.DisposeAsync();
        await services.DisposeAsync();
        factory.Dispose();
        logs.Dispose();
        folder.Dispose();
    }

    [Test]
    public async Task The_server_stays_closed_until_the_user_opens_it()
    {
        await server.StartAsync(CancellationToken.None);

        Assert.That(server.Status.Listening, Is.False);
        Assert.That(vault.Secrets, Is.Empty, "No certificate is made while the server is closed.");
        Assert.That(() => new TcpClient().Connect(IPAddress.Loopback, port), Throws.InstanceOf<SocketException>());
    }

    [Test]
    public async Task Opened_it_listens_in_HTTPS_with_a_certificate_kept_in_the_vault()
    {
        await OpenAsync();

        Assert.That(server.Status.Listening, Is.True);
        Assert.That(server.Status.Port, Is.EqualTo(port));
        Assert.That(server.Status.Fingerprint, Has.Length.EqualTo(64));
        Assert.That(vault.Secrets.Keys, Does.Contain(PhoneServerCertificate.Secret.Value));

        // The same certificate after a restart: the phones keep trusting the PC.
        var fingerprint = server.Status.Fingerprint;
        await server.StopAsync(CancellationToken.None);
        await using var again = new PhoneServer(services, settings, vault, NullLogger<PhoneServer>.Instance, port);
        await again.StartAsync(CancellationToken.None);
        Assert.That(again.Status.Fingerprint, Is.EqualTo(fingerprint));
    }

    [Test]
    public async Task Closing_it_in_the_settings_stops_it_at_once()
    {
        await OpenAsync();

        await settings.WriteAsync(PhoneServerOptions.Section, new PhoneServerOptions { Open = false });

        await WaitUntilAsync(() => !server.Status.Listening);
        Assert.That(server.Status.Addresses, Is.Empty);
    }

    [Test]
    public async Task A_phone_pairs_with_the_code_and_the_pinned_certificate_then_reaches_the_hub()
    {
        await OpenAsync();
        var code = services.GetRequiredService<PhonePairing>().Start();
        var store = new MemoryStore();
        var client = new PcPairingClient(store, new Named("Pixel"), NullLogger<PcPairingClient>.Instance);

        var outcome = await client.PairAsync(new PairingInvitation([Local], code.Digits, server.Status.Fingerprint));

        Assert.That(outcome, Is.EqualTo(PcPairingOutcome.Paired));
        Assert.That(store.Pc!.Fingerprint, Is.EqualTo(server.Status.Fingerprint));
        Assert.That(services.GetRequiredService<PhoneRegistry>().Phones.Single().Name, Is.EqualTo("Pixel"));

        // The link over HTTPS and WebSocket, with the token and the certificate of the pairing.
        await using var link = new SignalRPcLink(store, TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker());
        await link.StartAsync();
        await WaitUntilAsync(() => link.Status == PcLinkStatus.Connected);
    }

    [Test]
    public async Task Revoking_a_phone_closes_its_link_at_once()
    {
        await OpenAsync();
        var registry = services.GetRequiredService<PhoneRegistry>();
        var token = await registry.AddAsync("Pixel");
        var store = new MemoryStore { Pc = new PairedPc(Local, token, server.Status.Fingerprint, "PC") };
        await using var link = new SignalRPcLink(store, TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker());
        await link.StartAsync();
        await WaitUntilAsync(() => link.Status == PcLinkStatus.Connected);

        await registry.RevokeAsync(registry.Phones.Single().Id);

        await WaitUntilAsync(() => link.Status != PcLinkStatus.Connected);
        Assert.That(await link.SubmitTextAsync("Encore là ?"), Is.False);
    }

    [Test]
    public async Task Jarvis_rings_the_paired_phones_only_and_the_first_to_accept_takes_the_call()
    {
        await OpenAsync();
        var registry = services.GetRequiredService<PhoneRegistry>();
        var pixel = await registry.AddAsync("Pixel");
        var galaxy = await registry.AddAsync("Galaxy");
        await using var first = await PhoneHubAsync(pixel);
        await using var second = await PhoneHubAsync(galaxy);
        await using var stranger = await PhoneHubAsync("not-a-token", expectConnected: false);

        // A request notified, then still open after the delay (ADR 0032, section 1).
        var desk = services.GetRequiredService<PhoneRingDesk>();
        var open = request.Open();
        await desk.HandleAsync(new PhoneNoticeSent(open.Id, PhoneNoticeKind.Interaction), CancellationToken.None);
        ringClock.Advance(TimeSpan.FromMinutes(PhoneCallOptions.DefaultDelayMinutes));
        await desk.CheckAsync();

        await WaitUntilAsync(() => first.Rings.Count == 1 && second.Rings.Count == 1);
        var ring = first.Rings.Single();
        Assert.That(ring.Request, Is.EqualTo(open.Id));
        Assert.That(stranger.Rings, Is.Empty, "An unpaired device never hears Jarvis ring (US5.9).");
        Assert.That(stranger.Connection.State, Is.EqualTo(HubConnectionState.Disconnected));

        Assert.That(await second.Connection.InvokeAsync<bool>(PhoneLinkContract.AnswerCall, ring.Id), Is.True);
        Assert.That(await first.Connection.InvokeAsync<bool>(PhoneLinkContract.AnswerCall, ring.Id), Is.False, "Another phone took it.");
        await WaitUntilAsync(() => first.Cancelled.Contains(ring.Id));
        Assert.That(second.Cancelled, Is.Empty, "The phone that took the call stops by itself.");
        Assert.That(logs.Text, Does.Contain("Phone calls: " + ring.Id + " accepted by"));
    }

    [Test]
    public async Task Only_a_paired_phone_reads_the_call_log()
    {
        await OpenAsync();
        var registry = services.GetRequiredService<PhoneRegistry>();
        var pixel = await registry.AddAsync("Pixel");
        var pixelId = registry.Phones.Single().Id;
        var callLog = services.GetRequiredService<PhoneCallLog>();
        await callLog.HandleAsync(new Kazo.Jarvis.Kernel.Messages.Conversation.CallStateChanged(true, pixelId), CancellationToken.None);
        await callLog.HandleAsync(new Kazo.Jarvis.Kernel.Messages.Conversation.CallStateChanged(false, null), CancellationToken.None);
        await using var phone = await PhoneHubAsync(pixel);
        await using var stranger = await PhoneHubAsync("not-a-token", expectConnected: false);

        var page = await phone.Connection.InvokeAsync<PhoneCallLogPage>(PhoneLinkContract.GetCallLog, 0);

        Assert.Multiple(() =>
        {
            Assert.That(page.Calls, Has.Count.EqualTo(1));
            Assert.That(page.Calls[0].Direction, Is.EqualTo(CallDirection.UserCalls));
            Assert.That(page.Calls[0].Phone, Is.EqualTo("Pixel"), "The name given at the pairing, not the identity.");
            Assert.That(page.More, Is.False);
        });
        Assert.That(stranger.Connection.State, Is.EqualTo(HubConnectionState.Disconnected), "An unpaired device is closed before it can ask (US5.9).");
        Assert.That(() => stranger.Connection.InvokeAsync<PhoneCallLogPage>(PhoneLinkContract.GetCallLog, 0), Throws.Exception);
        Assert.That(logs.Text, Does.Contain("asked GetCallLog: page 0: 1 call(s)"));
    }

    [Test]
    public async Task A_call_accepted_on_the_ringing_screen_of_one_phone_stops_the_ringing_of_the_others()
    {
        await OpenAsync();
        var registry = services.GetRequiredService<PhoneRegistry>();
        var pixelRinger = new RecordingIncomingCall();
        var galaxyRinger = new RecordingIncomingCall();
        await using var pixel = new SignalRPcLink(
            new MemoryStore { Pc = new PairedPc(Local, await registry.AddAsync("Pixel"), server.Status.Fingerprint, "PC") },
            TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker(), incomingCall: pixelRinger);
        await using var galaxy = new SignalRPcLink(
            new MemoryStore { Pc = new PairedPc(Local, await registry.AddAsync("Galaxy"), server.Status.Fingerprint, "PC") },
            TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker(), incomingCall: galaxyRinger);
        await pixel.StartAsync();
        await galaxy.StartAsync();
        await WaitUntilAsync(() => pixel.Status == PcLinkStatus.Connected && galaxy.Status == PcLinkStatus.Connected);

        var desk = services.GetRequiredService<PhoneRingDesk>();
        var open = request.Open();
        await desk.HandleAsync(new PhoneNoticeSent(open.Id, PhoneNoticeKind.Interaction), CancellationToken.None);
        ringClock.Advance(TimeSpan.FromMinutes(PhoneCallOptions.DefaultDelayMinutes));
        await desk.CheckAsync();

        // Both phones ring through their native ringing (ADR 0032, section 10) and show the call in the app.
        await WaitUntilAsync(() => pixelRinger.Rung.Count == 1 && galaxyRinger.Rung.Count == 1);
        var ring = pixelRinger.Rung.Single();
        Assert.That(pixel.IncomingCall?.Id, Is.EqualTo(ring.Id));

        // "Accept" pressed on the lock screen of the Pixel: it takes the call, the Galaxy stops ringing.
        pixelRinger.Press(ring.Id, accept: true);

        await WaitUntilAsync(() => pixelRinger.Accepted.Contains(ring.Id) && galaxyRinger.Stopped.Contains(ring.Id));
        Assert.That(pixelRinger.Stopped, Is.Empty);
        Assert.That(galaxyRinger.Accepted, Is.Empty);
        await WaitUntilAsync(() => pixel.IncomingCall is null && galaxy.IncomingCall is null);
    }

    [Test]
    public async Task During_a_call_only_the_phone_of_the_call_shows_the_unlock_prompt_and_its_result_reaches_the_request()
    {
        await OpenAsync();
        var registry = services.GetRequiredService<PhoneRegistry>();
        var pixelUnlock = new RecordingUnlock();
        var galaxyUnlock = new RecordingUnlock();
        await using var pixel = new SignalRPcLink(
            new MemoryStore { Pc = new PairedPc(Local, await registry.AddAsync("Pixel"), server.Status.Fingerprint, "PC") },
            TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker(), unlock: pixelUnlock);
        await using var galaxy = new SignalRPcLink(
            new MemoryStore { Pc = new PairedPc(Local, await registry.AddAsync("Galaxy"), server.Status.Fingerprint, "PC") },
            TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker(), unlock: galaxyUnlock);
        await pixel.StartAsync();
        await galaxy.StartAsync();
        await WaitUntilAsync(() => pixel.Status == PcLinkStatus.Connected && galaxy.Status == PcLinkStatus.Connected);
        var open = request.Open();
        var pixelId = registry.Phones.Single(phone => phone.Name == "Pixel").Id;

        await services.GetRequiredService<PhoneNoticeDesk>().HandleAsync(
            new ConfirmationOnPhoneRequested(open.Id, pixelId, open.Summary, false), CancellationToken.None);

        await WaitUntilAsync(() => request.Unlocks.Count == 1);
        Assert.Multiple(() =>
        {
            Assert.That(pixelUnlock.Shown.Single().Id, Is.EqualTo(open.Id));
            Assert.That(galaxyUnlock.Shown, Is.Empty, "ADR 0032, section 6: only the phone of the call.");
            Assert.That(request.Unlocks.Single(), Is.EqualTo((open.Id, PhoneUnlockResult.Unlocked, "Pixel")));
        });
    }

    [Test]
    public async Task A_wrong_code_pairs_nothing()
    {
        await OpenAsync();
        var code = services.GetRequiredService<PhonePairing>().Start();
        var store = new MemoryStore();
        var client = new PcPairingClient(store, new Named("Pixel"), NullLogger<PcPairingClient>.Instance);

        var outcome = await client.PairAsync(new PairingInvitation([Local], code.Digits == "000000" ? "111111" : "000000", server.Status.Fingerprint));

        Assert.That(outcome, Is.EqualTo(PcPairingOutcome.WrongCode));
        Assert.That(store.Pc, Is.Null);
    }

    [Test]
    public async Task A_server_with_another_certificate_is_refused_before_the_code_is_sent()
    {
        await OpenAsync();
        var pairing = services.GetRequiredService<PhonePairing>();
        var code = pairing.Start();
        var store = new MemoryStore();
        var client = new PcPairingClient(store, new Named("Pixel"), NullLogger<PcPairingClient>.Instance);

        var outcome = await client.PairAsync(new PairingInvitation([Local], code.Digits, new string('A', 64)));

        Assert.That(outcome, Is.EqualTo(PcPairingOutcome.WrongCertificate));
        Assert.That(store.Pc, Is.Null);
        Assert.That(pairing.Current, Is.Not.Null, "The code never reached the server.");
    }

    [Test]
    public async Task A_link_with_another_pinned_certificate_never_connects()
    {
        await OpenAsync();
        var token = await services.GetRequiredService<PhoneRegistry>().AddAsync("Pixel");
        var store = new MemoryStore { Pc = new PairedPc(Local, token, new string('A', 64), "PC") };

        await using var link = new SignalRPcLink(store, TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker());
        await link.StartAsync();

        await WaitUntilAsync(() => link.Status == PcLinkStatus.Unreachable);
    }

    [Test]
    public async Task A_link_without_a_paired_PC_waits_on_the_pairing_screen_then_follows_the_pairing()
    {
        await OpenAsync();
        var token = await services.GetRequiredService<PhoneRegistry>().AddAsync("Pixel");
        var store = new MemoryStore();
        await using var link = new SignalRPcLink(store, TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker());

        await link.StartAsync();
        Assert.That(link.Status, Is.EqualTo(PcLinkStatus.NotPaired));

        await store.SaveAsync(new PairedPc(Local, token, server.Status.Fingerprint, "PC"));
        await WaitUntilAsync(() => link.Status == PcLinkStatus.Connected);

        await store.ForgetAsync();
        await WaitUntilAsync(() => link.Status == PcLinkStatus.NotPaired);
    }

    [Test]
    public async Task A_pairing_forgotten_as_the_link_connects_is_not_saved_back_by_the_addresses_of_the_PC()
    {
        await OpenAsync();
        var token = await services.GetRequiredService<PhoneRegistry>().AddAsync("Pixel");
        var store = new MemoryStore { Pc = new PairedPc(Local, token, server.Status.Fingerprint, "PC") };
        await using var link = new SignalRPcLink(store, TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker());

        // The user forgets the PC the very moment the link says "connected": the addresses the PC sent in the same
        // snapshot are learned afterwards, and must not bring the pairing back.
        var forgotten = 0;
        link.Changed += () =>
        {
            if (link.Status == PcLinkStatus.Connected && Interlocked.Exchange(ref forgotten, 1) == 0)
            {
                store.ForgetAsync().AsTask().GetAwaiter().GetResult();
            }
        };

        await link.StartAsync();
        await WaitUntilAsync(() => Volatile.Read(ref forgotten) == 1);
        await WaitUntilAsync(() => link.Status == PcLinkStatus.NotPaired);
        await Task.Delay(500);

        Assert.That(store.Pc, Is.Null, "The pairing stays forgotten.");
        Assert.That(link.Status, Is.EqualTo(PcLinkStatus.NotPaired));
    }

    [Test]
    public async Task The_log_of_the_PC_tells_a_whole_try_and_the_phone_adds_its_own_lines()
    {
        await OpenAsync();
        var code = services.GetRequiredService<PhonePairing>().Start();
        var store = new MemoryStore();
        var journal = new PhoneJournal();
        using var phoneLogs = LoggerFactory.Create(builder => builder.AddProvider(new PhoneJournalLoggerProvider(journal)));
        var client = new PcPairingClient(store, new Named("Pixel"), phoneLogs.CreateLogger<PcPairingClient>());

        Assert.That(await client.PairAsync(new PairingInvitation([Local], code.Digits, server.Status.Fingerprint)), Is.EqualTo(PcPairingOutcome.Paired));
        await using var link = new SignalRPcLink(store, TimeProvider.System, phoneLogs.CreateLogger<SignalRPcLink>(), new NoMicrophone(), new NoSpeaker(), journal: journal);
        await link.StartAsync();
        await WaitUntilAsync(() => link.Status == PcLinkStatus.Connected);
        await WaitUntilAsync(() => logs.Text.Contains("[phone Pixel]", StringComparison.Ordinal) && logs.Text.Contains("The PC is reached", StringComparison.Ordinal));

        // The PC side: the server, each connection and its TLS, the pairing, the link.
        var pc = logs.Text;
        Assert.That(pc, Does.Contain("The phone server listens on port " + port).And.Contain(server.Status.Fingerprint));
        Assert.That(pc, Does.Contain("A new certificate was made for the phone server"));
        Assert.That(pc, Does.Match(@"Connection \S+ from 127\.0\.0\.1:\d+"));
        Assert.That(pc, Does.Contain("TLS done"));
        Assert.That(pc, Does.Contain("A pairing code was drawn"));
        Assert.That(pc, Does.Contain("The phone « Pixel » is paired."));
        Assert.That(pc, Does.Contain("POST /phone-pair -> 200 for 127.0.0.1"));
        Assert.That(pc, Does.Match("Phone « Pixel » \\(\\w+\\) connected: link \\S+ from 127\\.0\\.0\\.1 over WebSockets"));

        // The phone side, in its journal and, sent over the link, in the log of the PC.
        var phone = journal.Export();
        Assert.That(phone, Does.Contain("Pairing starts.").And.Contain("answered the pairing with HTTP 200"));
        Assert.That(phone, Does.Contain("Reaching the PC").And.Contain("is the pinned one"));
        Assert.That(pc, Does.Contain("[phone Pixel]").And.Contain("Reaching the PC"));

        // Neither side ever writes the code or the token.
        Assert.That(pc + phone, Does.Not.Contain(code.Digits).And.Not.Contain(store.Pc!.Token));
    }

    [Test]
    public async Task A_refused_pairing_says_why_in_the_log_of_the_PC()
    {
        await OpenAsync();
        var code = services.GetRequiredService<PhonePairing>().Start();
        var client = new PcPairingClient(new MemoryStore(), new Named("Pixel"), NullLogger<PcPairingClient>.Instance);

        await client.PairAsync(new PairingInvitation([Local], code.Digits == "000000" ? "111111" : "000000", server.Status.Fingerprint));

        Assert.That(logs.Text, Does.Contain("The pairing of « Pixel » was refused: wrong code, try 1 of 5"));
        Assert.That(logs.Text, Does.Contain("POST /phone-pair -> 403"));
        Assert.That(logs.Text, Does.Not.Contain(code.Digits));
    }

    [Test]
    public async Task A_phone_that_refuses_the_certificate_leaves_a_line_on_both_sides()
    {
        await OpenAsync();
        var token = await services.GetRequiredService<PhoneRegistry>().AddAsync("Pixel");
        var store = new MemoryStore { Pc = new PairedPc(Local, token, new string('A', 64), "PC") };
        var journal = new PhoneJournal();
        using var phoneLogs = LoggerFactory.Create(builder => builder.AddProvider(new PhoneJournalLoggerProvider(journal)));

        await using var link = new SignalRPcLink(store, TimeProvider.System, phoneLogs.CreateLogger<SignalRPcLink>(), new NoMicrophone(), new NoSpeaker(), journal: journal);
        await link.StartAsync();
        await WaitUntilAsync(() => link.Status == PcLinkStatus.Unreachable);
        await WaitUntilAsync(() => logs.Text.Contains("closed after TLS without asking anything", StringComparison.Ordinal) || logs.Text.Contains("ended before TLS was done", StringComparison.Ordinal));

        Assert.That(journal.Export(), Does.Contain("certificate REFUSED").And.Contain(server.Status.Fingerprint).And.Contain("pair again"));
    }

    [Test]
    public async Task A_revoked_phone_is_told_apart_in_the_log_of_the_PC()
    {
        await OpenAsync();
        var store = new MemoryStore { Pc = new PairedPc(Local, "a-token-the-PC-never-gave", server.Status.Fingerprint, "PC") };

        await using var link = new SignalRPcLink(store, TimeProvider.System, NullLogger<SignalRPcLink>.Instance, new NoMicrophone(), new NoSpeaker());
        await link.StartAsync();

        await WaitUntilAsync(() => logs.Text.Contains("was refused: its token is unknown", StringComparison.Ordinal));
        Assert.That(logs.Text, Does.Not.Contain("a-token-the-PC-never-gave"));
    }

    [Test]
    public async Task A_phone_that_reaches_nothing_names_the_likely_cause_once()
    {
        // Nothing listens: the server is closed.
        var store = new MemoryStore { Pc = new PairedPc(Local, "token", null, "PC") };
        var journal = new PhoneJournal();
        using var phoneLogs = LoggerFactory.Create(builder => builder.AddProvider(new PhoneJournalLoggerProvider(journal)));

        await using var link = new SignalRPcLink(store, TimeProvider.System, phoneLogs.CreateLogger<SignalRPcLink>(), new NoMicrophone(), new NoSpeaker(), journal: journal);
        await link.StartAsync();
        await WaitUntilAsync(() => link.Status == PcLinkStatus.Unreachable);

        var text = journal.Export();
        Assert.That(text, Does.Contain("The PC was not reached (attempt 1)").And.Contain("nothing listens on this port"));
    }

    [Test]
    public async Task A_port_already_taken_is_told_and_does_not_throw()
    {
        using var taken = new TcpListener(IPAddress.Any, port);
        taken.Start();

        await OpenAsync(expectListening: false);

        Assert.That(server.Status.Listening, Is.False);
        Assert.That(server.Status.Problem, Is.Not.Null);
    }

    [TestCase("127.0.0.1", true)]
    [TestCase("::1", true)]
    [TestCase("10.0.0.5", true)]
    [TestCase("172.16.4.2", true)]
    [TestCase("172.32.0.1", false)]
    [TestCase("192.168.1.20", true)]
    [TestCase("100.101.102.103", true)]
    [TestCase("100.128.0.1", false)]
    [TestCase("fd7a:115c:a1e0::1", true)]
    [TestCase("fe80::1", true)]
    [TestCase("8.8.8.8", false)]
    [TestCase("2001:4860:4860::8888", false)]
    [TestCase("::ffff:192.168.1.20", true)]
    [TestCase("::ffff:8.8.8.8", false)]
    public void Only_the_local_network_the_VPN_and_this_PC_may_call(string address, bool allowed)
    {
        Assert.That(PhoneNetwork.IsAllowed(IPAddress.Parse(address)), Is.EqualTo(allowed));
    }

    [TestCase("::ffff:192.168.1.20", "192.168.1.20")]
    [TestCase("192.168.1.20", "192.168.1.20")]
    [TestCase("fe80::1", "fe80::1")]
    public void The_log_shows_a_caller_the_way_the_user_knows_its_address(string address, string shown)
    {
        Assert.That(PhoneNetwork.Shown(IPAddress.Parse(address)), Is.EqualTo(shown));
        Assert.That(PhoneNetwork.Shown(new IPEndPoint(IPAddress.Parse(address), 51000)), Is.EqualTo(shown + ":51000"));
    }

    [Test]
    public void Nobody_without_an_address_may_call()
    {
        Assert.That(PhoneNetwork.IsAllowed(null), Is.False);
    }

    private Uri Local => new($"https://127.0.0.1:{port}");

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                Assert.Fail("The condition was not met in time.");
            }

            await Task.Delay(50);
        }
    }

    private async Task OpenAsync(bool expectListening = true)
    {
        await server.StartAsync(CancellationToken.None);
        var changed = new TaskCompletionSource();
        server.Changed += () => changed.TrySetResult();
        await settings.WriteAsync(PhoneServerOptions.Section, new PhoneServerOptions { Open = true });
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(15));
        if (expectListening)
        {
            Assert.That(server.Status.Listening, Is.True, server.Status.Problem);
        }
    }

    // The link carries the voice too (ADR 0029); these tests only reach the PC.
    private sealed class NoMicrophone : IPhoneMicrophone
    {
        public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(NativeAvailability.Unavailable(NativeReasons.NoDevice));

        public Task<IPhoneCapture> StartAsync(CancellationToken cancellationToken = default) =>
            throw new NativeUnavailableException(NativeAvailability.Unavailable(NativeReasons.NoDevice));
    }

    private sealed class NoSpeaker : IPhoneSpeaker
    {
        public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(NativeAvailability.Unavailable(NativeReasons.NoDevice));

        public Task<bool> PlayAsync(PhoneVoiceClip clip, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public void Stop()
        {
        }
    }

    private sealed class MemoryStore : IPairedPcStore
    {
        public event Action? Changed;

        public PairedPc? Pc { get; set; }

        public ValueTask<PairedPc?> ReadAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(Pc);

        public ValueTask SaveAsync(PairedPc pc, CancellationToken cancellationToken = default)
        {
            Pc = pc;
            Changed?.Invoke();
            return ValueTask.CompletedTask;
        }

        public ValueTask ForgetAsync(CancellationToken cancellationToken = default)
        {
            Pc = null;
            Changed?.Invoke();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Named(string name) : IDeviceName
    {
        public string Name => name;
    }

    private sealed class IdleState : IAssistantStateReader
    {
        public AssistantState Current => AssistantState.Initial;
    }

    // A raw hub connection, as a phone makes it: the token of the pairing, and the certificate of the server pinned.
    private async Task<PhoneHub> PhoneHubAsync(string token, bool expectConnected = true)
    {
        var fingerprint = server.Status.Fingerprint!;
        bool Pinned(System.Security.Cryptography.X509Certificates.X509Certificate? certificate) =>
            certificate is not null && string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(certificate.GetRawCertData())), fingerprint, StringComparison.OrdinalIgnoreCase);
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(Local, PhoneLinkContract.HubPath), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                options.HttpMessageHandlerFactory = handler =>
                {
                    if (handler is HttpClientHandler client)
                    {
                        client.ServerCertificateCustomValidationCallback = (_, certificate, _, _) => Pinned(certificate);
                    }

                    return handler;
                };
                options.WebSocketConfiguration = socket => socket.RemoteCertificateValidationCallback = (_, certificate, _, _) => Pinned(certificate);
            })
            .Build();
        var hub = new PhoneHub(connection);
        connection.On<PhoneRing>(PhoneLinkContract.Ring, ring =>
        {
            lock (hub.Rings)
            {
                hub.Rings.Add(ring);
            }
        });
        connection.On<Guid>(PhoneLinkContract.CancelRing, ring =>
        {
            lock (hub.Cancelled)
            {
                hub.Cancelled.Add(ring);
            }
        });
        await connection.StartAsync();
        if (expectConnected)
        {
            // The hub knows the link once it answered a first call.
            await connection.InvokeAsync<PhoneSnapshot>(PhoneLinkContract.GetSnapshot);
        }
        else
        {
            await WaitUntilAsync(() => connection.State == HubConnectionState.Disconnected);
        }

        return hub;
    }

    private sealed class PhoneHub(HubConnection connection) : IAsyncDisposable
    {
        public HubConnection Connection { get; } = connection;

        public List<PhoneRing> Rings { get; } = [];

        public List<Guid> Cancelled { get; } = [];

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }

    private sealed class RecordingUnlock : IPhoneUnlock
    {
        public ConcurrentQueue<PhoneConfirmation> Shown { get; } = new();

        public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

        public Task<PhoneUnlockResult> UnlockAsync(PhoneConfirmation confirmation, CancellationToken cancellationToken = default)
        {
            Shown.Enqueue(confirmation);
            return Task.FromResult(PhoneUnlockResult.Unlocked);
        }
    }

    private sealed class RecordingIncomingCall : IIncomingCall
    {
        public event Action<Guid, bool>? Answered;

        public ConcurrentQueue<PhoneRing> Rung { get; } = new();

        public ConcurrentQueue<Guid> Accepted { get; } = new();

        public ConcurrentQueue<Guid> Stopped { get; } = new();

        public Task<NativeAvailability> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(NativeAvailability.Available);

        public void Ring(PhoneRing ring) => Rung.Enqueue(ring);

        public void Accept(Guid ring) => Accepted.Enqueue(ring);

        public void Stop(Guid ring) => Stopped.Enqueue(ring);

        public void Press(Guid ring, bool accept) => Answered?.Invoke(ring, accept);
    }

    private sealed class OneRequest : IOpenConfirmations
    {
        public event Action? Changed;

        public OpenConfirmation? Current { get; private set; }

        public OpenConfirmation Open()
        {
            var asked = new ConfirmationRequest(new ActionRequester(RequesterKind.Session, "claude-code"), "write_note", "Écrire la note.", "{}", ActionClass.Sensitive, ActionContext.None);
            Current = new OpenConfirmation(Guid.NewGuid(), asked, "Écrire la note.", false);
            Changed?.Invoke();
            return Current;
        }

        public void Click(Guid id, bool approved) => throw new NotSupportedException();

        public bool AnswerFromPhone(Guid id, bool approved, string phone, bool inApp) => throw new NotSupportedException();

        public ConcurrentQueue<(Guid Id, PhoneUnlockResult Result, string Phone)> Unlocks { get; } = new();

        public bool AnswerFromCall(Guid id, PhoneUnlockResult result, string phone)
        {
            Unlocks.Enqueue((id, result, phone));
            return Current?.Id == id;
        }
    }

    private sealed class SilentBus : IMessageBus
    {
        public ValueTask PublishAsync<TEvent>(TEvent message, CancellationToken cancellationToken = default)
            where TEvent : IEvent => ValueTask.CompletedTask;

        public ValueTask<TResult> SendAsync<TResult>(IRequest<TResult> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
            where TEvent : IEvent => throw new NotSupportedException();
    }
}
