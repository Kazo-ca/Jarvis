using Kazo.Jarvis.Features.Conversation.Dialogue;
using Kazo.Jarvis.Kernel.Assistant;
using Kazo.Jarvis.Kernel.Localization;
using Kazo.Jarvis.Kernel.Messages.Assistant;
using Kazo.Jarvis.Kernel.Messages.Speech;
using Kazo.Jarvis.Kernel.Messages.Voice;
using Kazo.Jarvis.Tests.Unit.Kernel.Tools;
using Microsoft.Extensions.AI;

namespace Kazo.Jarvis.Tests.Unit.Features.Conversation;

/// <content>
/// The agents in a turn (ADR 0025, sections 4, 8 and 9): the Jarvis agent receives the request with its own tools
/// and answers a simple one in a single call; it hands the rest over, and the turn continues with the agent named,
/// its instructions and its tools; an agent gives back what is not for it; the user may choose the agent of a typed
/// request. Runs with the real catalog of the agents over files in memory.
/// </content>
public sealed partial class ConversationEngineTests
{
    private const string WithAgents = "Agents";

    private static string[] Offered((IReadOnlyList<ChatMessage> Messages, ChatOptions? Options) call) =>
        [.. (call.Options?.Tools ?? []).Select(tool => tool.Name)];

    private (FakeTool Clock, FakeTool Search) RegisterClockAndSearch()
    {
        var clock = new FakeTool("get_datetime");
        var search = new FakeTool("web_search") { Run = (_, _) => ValueTask.FromResult("Paris : 12 °C.") };
        registry.Register(clock);
        registry.Register(search);
        return (clock, search);
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task The_Jarvis_agent_answers_a_simple_request_in_one_call_with_its_own_tools()
    {
        RegisterClockAndSearch();

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Bonsoir"));
        await TurnStoredAsync();

        var call = client.Calls.Single();
        Assert.Multiple(() =>
        {
            Assert.That(Offered(call), Is.EqualTo(new[] { "get_datetime", "hand_to_agent" }), "Never the tools of the other agents (section 4).");
            Assert.That(call.Options?.Tools?.Single(tool => tool.Name == "hand_to_agent").Description, Does.Contain("- Web: "), "One line per agent.");
            Assert.That(call.Options?.Instructions, Does.Contain("Tu reçois chaque demande."), "The instructions of the agent are in the system message.");
            Assert.That(journal.Turns.Single().Agent, Is.EqualTo("Jarvis"));
            Assert.That(journal.Turns.Single().ToolCalls, Is.Empty);
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task A_request_handed_over_continues_with_the_agent_named_its_instructions_and_its_tools()
    {
        var (_, search) = RegisterClockAndSearch();
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "web"), ("reason", "Une recherche."))]);
        client.Rounds.Enqueue([Call("web_search", "call_2", ("text", "météo Paris"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Cherche la météo à Paris."));
        await TurnStoredAsync();

        var stored = journal.Turns.Single();
        Assert.Multiple(() =>
        {
            Assert.That(client.Calls, Has.Count.EqualTo(3), "The Jarvis agent, then the Web agent twice: its call and its answer.");
            Assert.That(Offered(client.Calls[1]), Is.EqualTo(new[] { "web_search", "return_to_jarvis" }));
            Assert.That(client.Calls[1].Options?.Instructions, Does.Contain("Cite la source"));
            Assert.That(client.Calls[1].Options?.Instructions, Does.Not.Contain("Tu reçois chaque demande."));
            Assert.That(client.Calls[1].Messages.Select(message => message.Role), Is.EqualTo(new[] { ChatRole.User }), "The next agent gets the request as the user made it.");
            Assert.That(client.Calls[1].Messages.Single().Text, Is.EqualTo("Cherche la météo à Paris."));

            Assert.That(search.Invoked, Has.Count.EqualTo(1));
            Assert.That(stored.Agent, Is.EqualTo("Web"));
            Assert.That(stored.ToolCalls.Select(call => (call.Name, call.Outcome)), Is.EqualTo(new[] { ("hand_to_agent", ToolCallOutcome.Done), ("web_search", ToolCallOutcome.Done) }));
            Assert.That(stored.ToolCalls[0].Result, Is.EqualTo("La main est passée à l'agent Web, qui répond maintenant."));
            Assert.That(stored.Answer, Is.EqualTo("Bonsoir, Monsieur. Il est neuf heures."));
            Assert.That(stored.Outcome, Is.EqualTo(TurnOutcome.Answered));
            Assert.That(stored.InputTokens, Is.EqualTo(320), "The tokens of the three requests.");
            Assert.That(Published<SentenceToSpeak>(), Is.Empty, "A typed request gets a written answer only.");
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task By_voice_Jarvis_says_that_it_hands_over_when_the_model_did_not()
    {
        RegisterClockAndSearch();
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "Web"))]);

        var turn = await StartSpokenTurnAsync();
        await Bus.PublishAsync(new UtteranceTranscribed(turn, "Cherche la météo.", AssistantLanguage.French, TimeSpan.FromSeconds(1), TimeSpan.Zero));
        await engine.LastAnswer.WaitAsync(Wait);

        Assert.That(Published<SentenceToSpeak>().Select(sentence => sentence.Text),
            Is.EqualTo(new[] { "Je passe la main à l'agent Web.", "Bonsoir, Monsieur.", "Il est neuf heures." }));
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task By_voice_the_words_of_the_model_are_enough_when_it_said_it_hands_over()
    {
        RegisterClockAndSearch();
        client.Rounds.Enqueue(["Je vérifie cela. ", Call("hand_to_agent", "call_1", ("agent", "Web"))]);

        var turn = await StartSpokenTurnAsync();
        await Bus.PublishAsync(new UtteranceTranscribed(turn, "Cherche la météo.", AssistantLanguage.French, TimeSpan.FromSeconds(1), TimeSpan.Zero));
        await engine.LastAnswer.WaitAsync(Wait);

        Assert.That(Published<SentenceToSpeak>().Select(sentence => sentence.Text),
            Is.EqualTo(new[] { "Je vérifie cela.", "Bonsoir, Monsieur.", "Il est neuf heures." }));
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task An_unknown_agent_is_refused_and_the_Jarvis_agent_keeps_the_hand()
    {
        RegisterClockAndSearch();
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "Cuisine"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Une recette ?"));
        await TurnStoredAsync();

        var stored = journal.Turns.Single();
        Assert.Multiple(() =>
        {
            Assert.That(client.Calls, Has.Count.EqualTo(2));
            Assert.That(Offered(client.Calls[1]), Is.EqualTo(new[] { "get_datetime", "hand_to_agent" }), "Still the Jarvis agent.");
            Assert.That(ResultOf(client.Calls[1].Messages[^1]), Is.EqualTo("La main n'a pas changé : aucun agent ne s'appelle « Cuisine ». Agents connus : Web. Réponds toi-même ou nomme l'un d'eux."));
            Assert.That(stored.ToolCalls.Single().Outcome, Is.EqualTo(ToolCallOutcome.Failed));
            Assert.That(stored.Agent, Is.EqualTo("Jarvis"));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task An_agent_cannot_call_the_tool_of_another_agent()
    {
        var (_, search) = RegisterClockAndSearch();
        client.Rounds.Enqueue([Call("web_search", "call_1", ("text", "météo"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Cherche la météo."));
        await TurnStoredAsync();

        var call = journal.Turns.Single().ToolCalls.Single();
        Assert.Multiple(() =>
        {
            Assert.That(search.Invoked, Is.Empty);
            Assert.That(call.Outcome, Is.EqualTo(ToolCallOutcome.Denied));
            Assert.That(call.Denial, Is.EqualTo("NotThisAgent"));
            Assert.That(call.Result, Is.EqualTo("Refusé : cet outil n'est pas un de ceux de cet agent."));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task A_typed_request_goes_straight_to_the_agent_the_user_chose()
    {
        RegisterClockAndSearch();
        agentChoice!.Chosen = "web";

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Météo à Paris ?"));
        await TurnStoredAsync();

        Assert.Multiple(() =>
        {
            Assert.That(Offered(client.Calls.Single()), Is.EqualTo(new[] { "web_search", "return_to_jarvis" }), "One call, without the Jarvis agent.");
            Assert.That(journal.Turns.Single().Agent, Is.EqualTo("Web"));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task By_voice_the_Jarvis_agent_receives_the_request_whatever_the_choice()
    {
        RegisterClockAndSearch();
        agentChoice!.Chosen = "web";

        var turn = await StartSpokenTurnAsync();
        await Bus.PublishAsync(new UtteranceTranscribed(turn, "Bonsoir", AssistantLanguage.French, TimeSpan.FromSeconds(1), TimeSpan.Zero));
        await engine.LastAnswer.WaitAsync(Wait);

        Assert.That(Offered(client.Calls.Single()), Is.EqualTo(new[] { "get_datetime", "hand_to_agent" }));
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task An_agent_gives_back_what_is_not_for_it_and_the_Jarvis_agent_answers_without_handing_over_again()
    {
        RegisterClockAndSearch();
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "Web"))]);
        client.Rounds.Enqueue([Call("return_to_jarvis", "call_2", ("reason", "Ce n'est pas une recherche."))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Quelle heure est-il ?"));
        await TurnStoredAsync();

        var stored = journal.Turns.Single();
        Assert.Multiple(() =>
        {
            Assert.That(client.Calls, Has.Count.EqualTo(3));
            Assert.That(Offered(client.Calls[2]), Is.EqualTo(new[] { "get_datetime" }), "The hand does not go round.");
            Assert.That(client.Calls[2].Options?.Instructions, Does.Contain("Tu reçois chaque demande."));
            Assert.That(stored.ToolCalls.Select(call => call.Name), Is.EqualTo(new[] { "hand_to_agent", "return_to_jarvis" }));
            Assert.That(stored.Agent, Is.EqualTo("Jarvis"));
            Assert.That(stored.Answer, Is.EqualTo("Bonsoir, Monsieur. Il est neuf heures."));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task An_agent_file_changed_by_the_user_applies_to_the_next_turn()
    {
        RegisterClockAndSearch();
        agentFiles!.Save("jarvis", "---\nname: Jarvis\ndescription: Tout.\ntools: get_datetime, web_search\n---\nRéponds en alexandrins.");
        agentFiles.Delete("web");

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Bonsoir"));
        await TurnStoredAsync();

        var call = client.Calls.Single();
        Assert.Multiple(() =>
        {
            Assert.That(Offered(call), Is.EqualTo(new[] { "get_datetime", "web_search" }), "Nobody else has a tool: no hand, one call.");
            Assert.That(call.Options?.Instructions, Does.Contain("Réponds en alexandrins."));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task An_agent_gets_its_own_memory_after_the_memory_of_the_user_and_no_other()
    {
        RegisterClockAndSearch();
        memory.Recall = new Kazo.Jarvis.Kernel.Conversation.MemoryRecall("[Mémoire]\n- L'utilisateur s'appelle Benoit.\n[Fin de la mémoire]", null);
        memory.OfAgents["web"] = "[Mémoire de l'agent]\n- L'utilisateur préfère Météo-Média.\n[Fin de la mémoire de l'agent]";
        memory.OfAgents["files"] = "[Mémoire de l'agent]\n- Le dossier des factures est D:\\Factures.\n[Fin de la mémoire de l'agent]";
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "web"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Cherche la météo à Paris."));
        await TurnStoredAsync();

        Assert.Multiple(() =>
        {
            Assert.That(client.Calls[0].Options?.Instructions, Does.Contain("Benoit").And.Not.Contain("Météo-Média"), "The Jarvis agent has the memory of the user only.");
            Assert.That(client.Calls[1].Options?.Instructions, Does.Contain("Benoit").And.Contain("Météo-Média"), "The agent that answers gets its own memory too (section 5).");
            Assert.That(client.Calls[1].Options?.Instructions, Does.Not.Contain("Factures"), "Never the memory of another agent.");
            Assert.That(client.Calls[1].Options?.Instructions?.IndexOf("Benoit", StringComparison.Ordinal),
                Is.LessThan(client.Calls[1].Options?.Instructions?.IndexOf("Météo-Média", StringComparison.Ordinal)));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task An_agent_memory_that_fails_never_holds_the_answer()
    {
        RegisterClockAndSearch();
        memory.AgentFailure = new InvalidOperationException("no store");
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "web"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Cherche la météo à Paris."));
        await TurnStoredAsync();

        Assert.That(journal.Turns.Single().Agent, Is.EqualTo("Web"));
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task A_tool_made_for_every_agent_is_offered_to_the_others_and_knows_who_calls()
    {
        RegisterClockAndSearch();
        var note = new FakeTool("remember_agent_fact") { ForEveryAgent = true };
        registry.Register(note);
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "web"))]);
        client.Rounds.Enqueue([Call("remember_agent_fact", "call_2", ("text", "L'utilisateur préfère Météo-Média."))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Pour la météo, prends toujours Météo-Média."));
        await TurnStoredAsync();

        Assert.Multiple(() =>
        {
            Assert.That(Offered(client.Calls[0]), Has.None.EqualTo("remember_agent_fact"), "The memory of the Jarvis agent is the memory of the user.");
            Assert.That(Offered(client.Calls[1]), Is.EqualTo(new[] { "web_search", "remember_agent_fact", "return_to_jarvis" }));
            Assert.That(note.Agents, Is.EqualTo(new[] { "web" }), "The fact goes to the memory of the agent that calls.");
        });
    }

    // ----- The project of a turn (ADR 0025, sections 6 and 10) -----

    private async Task CreateKazoOsAsync()
    {
        registry.Register(new FakeTool("read_file"));
        await projects!.AddAsync("Kazo OS", "/projets/kazo-os");
        await projects.AddAsync("Maison", "/projets/maison");
        projectFiles!.Texts["/projets/kazo-os/JARVIS.md"] = "Reste à faire : le pilote réseau.";
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task The_Jarvis_agent_names_the_project_with_the_agent_and_that_agent_is_told_its_folder_and_memory()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "Projet"), ("project", "kazo os"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Il nous reste quoi à faire dans le système ?"));
        await TurnStoredAsync();

        var hand = client.Calls[0].Options!.Tools!.Single(tool => tool.Name == "hand_to_agent");
        Assert.Multiple(() =>
        {
            Assert.That(hand.Description, Does.Contain("Projets de l'utilisateur : Kazo OS, Maison."));
            Assert.That(client.Calls[0].Options?.Instructions, Does.Not.Contain("[Projet]\n"), "The request of the Jarvis agent stays short.");
            Assert.That(client.Calls[1].Options?.Instructions, Does.Contain("[Projet]\nNom : Kazo OS\nDossier : /projets/kazo-os\n").And.Contain("Reste à faire : le pilote réseau."));
            Assert.That(client.Calls[1].Options?.Instructions, Does.Contain("Tu reçois le projet demandé"), "The instructions of the one « Projet » agent.");
            Assert.That(journal.Turns.Single().Agent, Is.EqualTo("Projet"));
            Assert.That(journal.Turns.Single().Project, Is.EqualTo("Kazo OS"));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task A_project_named_in_the_request_is_told_to_the_agent_even_when_the_hand_names_none_or_an_unknown_one()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "Projet"), ("project", "Jardin"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Dans Kazo Os, il nous reste quoi à faire ?"));
        await TurnStoredAsync();

        Assert.Multiple(() =>
        {
            Assert.That(client.Calls[1].Options?.Instructions, Does.Contain("Nom : Kazo OS"), "A name no project has changes nothing.");
            Assert.That(journal.Turns.Single().Project, Is.EqualTo("Kazo OS"));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    [Property("ClaudeTasks", "yes")]
    public async Task A_work_handed_to_Claude_Code_about_a_project_starts_in_the_folder_of_that_project()
    {
        await CreateKazoOsAsync();

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Demande à Claude Code de corriger le pilote réseau de Kazo OS."));
        await TurnStoredAsync();
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Demande à Claude Code de ranger le dépôt."));
        await TurnStoredAsync();

        Assert.That(claudeTasks!.Started.Select(started => started.Request.Folder), Is.EqualTo(new[] { "/projets/kazo-os", null }), "Without a project the request names the folder, as before.");
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task During_a_call_the_agent_that_answered_keeps_the_hand_with_its_project_until_Jarvis_is_asked_back_or_goodbye_is_said()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();

        // « On doit discuter de… » starts the call (ADR 0025, section 12); the Jarvis agent sorts as usual.
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "Projet"), ("project", "Kazo OS"))]);
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("On doit discuter de Kazo OS."));
        await TurnStoredAsync();
        var afterOpening = (callMode.Active, callMode.Agent, callMode.Project);

        // The next turn goes straight to the agent that kept the hand, with the project of the call.
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Et ensuite ?"));
        await TurnStoredAsync();
        var kept = client.Calls[2];
        var second = journal.Turns[^1];

        // Back to Jarvis: the call goes on, with the Jarvis agent.
        client.Rounds.Enqueue([Call("return_to_jarvis", "call_2")]);
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Reviens à Jarvis."));
        await TurnStoredAsync();
        var afterReturn = (callMode.Active, callMode.Agent);
        var asked = client.Calls.Count;

        // Goodbye ends it, said by Jarvis without the model; then nothing is kept.
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Au revoir !"));
        await TurnStoredAsync();
        var goodbye = journal.Turns[^1];

        Assert.Multiple(() =>
        {
            Assert.That(afterOpening, Is.EqualTo((true, "project", "kazo-os")));
            Assert.That(client.Calls, Has.Count.EqualTo(asked), "No model for a goodbye.");
            Assert.That(kept.Options?.Instructions, Does.Contain("Tu reçois le projet demandé").And.Contain("[Projet]\nNom : Kazo OS"));
            Assert.That(kept.Options!.Tools!.Select(tool => tool.Name), Does.Contain("return_to_jarvis").And.Not.Contain("hand_to_agent"));
            Assert.That((second.Agent, second.Project), Is.EqualTo(("Projet", "Kazo OS")));
            Assert.That(afterReturn, Is.EqualTo((true, (string?)null)));
            Assert.That((goodbye.Answer, goodbye.Outcome), Is.EqualTo(("Au revoir.", TurnOutcome.Answered)));
            Assert.That(callMode.Active, Is.False);
        });
    }

    [Test]
    public async Task During_a_call_Jarvis_listens_to_what_follows_a_spoken_turn_without_the_wake_word()
    {
        // Outside a call, a spoken turn ends at rest.
        var turn = await StartSpokenTurnAsync();
        await SpeakAnswerAsync(turn, "Quelle heure est-il ?");
        var outside = State.Current.Phase;

        callMode.Start();
        turn = await StartSpokenTurnAsync();
        await SpeakAnswerAsync(turn, "Et demain ?");
        var after = (State.Current.Phase, State.Current.CurrentTurn != turn);

        // Nothing heard: Jarvis listens again, three times in all, then waits for the wake word or a click.
        var silences = 0;
        while (State.Current.Phase == AssistantPhase.Listening && silences < 10)
        {
            await Bus.PublishAsync<AssistantInput>(new NothingHeard(State.Current.CurrentTurn));
            silences++;
        }

        // A typed turn does not start listening, and a listening the user cancels is not started again.
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Bonsoir"));
        await TurnStoredAsync();
        var afterTyped = State.Current.Phase;
        await Bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Hotkey));
        await Bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Hotkey));
        var afterCancel = State.Current.Phase;

        // Words heard start the count again; a muted microphone is never opened by the call.
        turn = await StartSpokenTurnAsync();
        await SpeakAnswerAsync(turn, "Et après ?");
        var again = State.Current.Phase;
        await Bus.PublishAsync<AssistantInput>(new MicrophoneMuteChanged(true));
        await Bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Call));

        Assert.Multiple(() =>
        {
            Assert.That(outside, Is.EqualTo(AssistantPhase.Idle));
            Assert.That(after, Is.EqualTo((AssistantPhase.Listening, true)));
            Assert.That(silences, Is.EqualTo(CallMode.MostSilences));
            Assert.That(afterTyped, Is.EqualTo(AssistantPhase.Idle));
            Assert.That(afterCancel, Is.EqualTo(AssistantPhase.Idle));
            Assert.That(again, Is.EqualTo(AssistantPhase.Listening));
            Assert.That(State.Current.Phase, Is.EqualTo(AssistantPhase.Idle));
            Assert.That(callMode.Active, Is.True, "Silence never ends a call: goodbye does.");
        });
    }

    [Test]
    public async Task The_first_sentence_of_a_call_from_a_phone_is_said_on_it_then_Jarvis_listens_to_it()
    {
        callMode.Start("Pixel");

        // ADR 0032, section 8: « Oui, Monsieur ? » is an announcement turn on the phone, followed by listening.
        await Bus.PublishAsync<AssistantInput>(new AnnouncementSubmitted("Oui, Monsieur ?") { Device = "Pixel" });
        var greeting = State.Current.CurrentTurn;
        var device = State.Current.TurnDevice;
        await Bus.PublishAsync<AssistantInput>(new FirstSentenceReady(greeting));
        await Bus.PublishAsync<AssistantInput>(new SpeechEnded(greeting));

        await Eventually(() => State.Current.Phase == AssistantPhase.Listening);
        Assert.Multiple(() =>
        {
            Assert.That(device, Is.EqualTo("Pixel"));
            Assert.That(State.Current.CurrentTurn, Is.Not.EqualTo(greeting));
            Assert.That(State.Current.TurnDevice, Is.EqualTo("Pixel"));
        });

        // Outside a call, an announcement on the PC ends at rest.
        await Bus.PublishAsync<AssistantInput>(new StopRequested());
        callMode.End();
        await Bus.PublishAsync<AssistantInput>(new AnnouncementSubmitted("La session est terminée."));
        var announcement = State.Current.CurrentTurn;
        await Bus.PublishAsync<AssistantInput>(new FirstSentenceReady(announcement));
        await Bus.PublishAsync<AssistantInput>(new SpeechEnded(announcement));
        Assert.That(State.Current.Phase, Is.EqualTo(AssistantPhase.Idle));
    }

    [Test]
    public void A_call_starts_on_a_few_sentences_and_ends_on_a_goodbye_alone()
    {
        Assert.Multiple(() =>
        {
            Assert.That(CallMode.Opens("Jarvis, on doit discuter du projet Kazo OS."), Is.True);
            Assert.That(CallMode.Opens("Il faut qu'on parle du problème de réseau"), Is.True);
            Assert.That(CallMode.Opens("We need to talk about the kitchen lights."), Is.True);
            Assert.That(CallMode.Opens("Quelle heure est-il ?"), Is.False);
            Assert.That(CallMode.Opens(null), Is.False);
            Assert.That(CallMode.IsGoodbye(" Au revoir, Jarvis ! "), Is.True);
            Assert.That(CallMode.IsGoodbye("Goodbye."), Is.True);
            Assert.That(CallMode.IsGoodbye("Dis au revoir à Marie dans le message"), Is.False);
            Assert.That(CallMode.IsGoodbye(string.Empty), Is.False);
        });
    }

    private async Task SpeakAnswerAsync(TurnId turn, string heard)
    {
        await Bus.PublishAsync(new UtteranceTranscribed(turn, heard, AssistantLanguage.French, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(300)));
        await engine.LastAnswer.WaitAsync(Wait);
        await Bus.PublishAsync<AssistantInput>(new FirstSentenceReady(turn));
        await Bus.PublishAsync<AssistantInput>(new SpeechEnded(turn));
        await engine.LastSave.WaitAsync(Wait);
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task Without_a_project_named_only_the_memory_of_the_agent_is_sent()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        memory.OfAgents["project"] = "[Mémoire de l'agent]\n- L'utilisateur veut des réponses courtes.\n[Fin de la mémoire de l'agent]";
        client.Rounds.Enqueue([Call("hand_to_agent", "call_1", ("agent", "Projet"))]);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Il nous reste quoi à faire ?"));
        await TurnStoredAsync();

        Assert.Multiple(() =>
        {
            Assert.That(client.Calls[1].Options?.Instructions, Does.Contain("réponses courtes").And.Not.Contain("[Projet]\n"), "Section 10: no block without a project.");
            Assert.That(journal.Turns.Single().Project, Is.Null);
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task The_project_chosen_in_the_window_applies_to_a_typed_request_after_the_memory_of_the_agent()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        memory.OfAgents["project"] = "[Mémoire de l'agent]\n- L'utilisateur veut des réponses courtes.\n[Fin de la mémoire de l'agent]";
        agentChoice!.Chosen = "project";
        agentChoice.Project = "maison";

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Il nous reste quoi à faire ?"));
        await TurnStoredAsync();

        var instructions = client.Calls.Single().Options?.Instructions;
        Assert.Multiple(() =>
        {
            Assert.That(instructions, Does.Contain("Nom : Maison").And.Contain("Le projet n'a pas encore de mémoire"));
            Assert.That(instructions?.IndexOf("réponses courtes", StringComparison.Ordinal), Is.LessThan(instructions?.IndexOf("[Projet]\n", StringComparison.Ordinal)));
            Assert.That(journal.Turns.Single().Project, Is.EqualTo("Maison"));
        });
    }

    // ----- Written in the thread of a subject (ADR 0026, section 4) -----

    [Test]
    [Property(WithAgents, "yes")]
    public async Task A_request_written_in_the_thread_of_a_subject_goes_to_the_agent_of_the_project_with_the_project_and_the_subject()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        var thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", "branch:pilote-reseau");

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Il nous reste quoi à faire ?") { Thread = thread });
        await TurnStoredAsync();

        var instructions = client.Calls.Single().Options?.Instructions;
        var stored = journal.Turns.Single();
        Assert.Multiple(() =>
        {
            Assert.That(instructions, Does.Contain("Tu reçois le projet demandé"), "The agent of the project answers, without a hand-over.");
            Assert.That(instructions, Does.Contain("Nom : Kazo OS").And.Contain("Reste à faire : le pilote réseau."));
            Assert.That(instructions, Does.Contain("dans le fil du sujet « pilote-reseau » du projet."));
            Assert.That((stored.Agent, stored.Project, stored.Thread), Is.EqualTo(("Projet", "Kazo OS", thread)));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task An_answer_to_a_task_of_the_subject_names_the_task_and_its_title_to_the_agent()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        var thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", "branch:pilote-reseau", "task-7", "T3", "Écrire le pilote");

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("oui, on fait comme ça") { Thread = thread });
        await TurnStoredAsync();

        Assert.That(
            client.Calls.Single().Options?.Instructions,
            Does.Contain("dans le fil du sujet « pilote-reseau » du projet, en réponse à sa tâche T3, dont le titre est : « Écrire le pilote »."));
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task The_messages_of_a_thread_are_the_turns_written_in_it_and_no_other()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        var thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", "branch:pilote-reseau");
        using var threads = new SubjectThreads(journal);
        var changes = 0;
        threads.Changed += () => changes++;

        client.Rounds.Enqueue(["Le pilote réseau."]);
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Il nous reste quoi à faire ?") { Thread = thread });
        await TurnStoredAsync();

        var message = threads.Of("kazo-os", "branch:pilote-reseau").Single();
        Assert.Multiple(() =>
        {
            Assert.That((message.Request, message.Answer, message.Agent, message.Pending), Is.EqualTo(("Il nous reste quoi à faire ?", "Le pilote réseau.", "Projet", false)));
            Assert.That(threads.Of("kazo-os", "branch:autre"), Is.Empty);
            Assert.That(threads.Of("maison", "branch:pilote-reseau"), Is.Empty);
            Assert.That(changes, Is.GreaterThan(0));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    [Property(WithClaudeTasks, "yes")]
    public async Task A_work_handed_to_Claude_Code_from_the_thread_of_a_subject_of_a_project_is_a_task_of_that_subject()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Demande à Claude Code de corriger le pilote.") { Thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", "subject:pilote") });
        await TurnStoredAsync();
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Demande à Claude Code de ranger le dépôt.") { Thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("_general", "kazo-bar") });
        await Eventually(() => claudeTasks!.Started.Count == 2);

        Assert.Multiple(() =>
        {
            Assert.That((claudeTasks!.Started[0].Request.Topic, claudeTasks.Started[0].Request.Folder), Is.EqualTo(("subject:pilote", "/projets/kazo-os")));
            Assert.That(claudeTasks.Started[1].Request.Topic, Is.Null, "Outside a project the folder of the work is its subject.");
        });
    }

    // ----- The thread of the project itself (ADR 0026, section 2) -----

    [Test]
    [Property(WithAgents, "yes")]
    [Property(WithClaudeTasks, "yes")]
    public async Task A_request_written_in_the_thread_of_the_project_goes_to_its_agent_and_a_work_asked_there_has_no_subject()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        var thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", Kazo.Jarvis.Kernel.Conversation.ThreadAddress.ProjectThread);

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Il nous reste quoi à faire ?") { Thread = thread });
        await TurnStoredAsync();
        var instructions = client.Calls.Single().Options?.Instructions;
        var stored = journal.Turns.Single();
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Demande à Claude Code de corriger le pilote.") { Thread = thread });
        await Eventually(() => claudeTasks!.Started.Count == 1);

        Assert.Multiple(() =>
        {
            Assert.That(instructions, Does.Contain("Tu reçois le projet demandé").And.Contain("Nom : Kazo OS"));
            Assert.That(instructions, Does.Contain("dans le fil du projet lui-même").And.Not.Contain("fil du sujet"));
            Assert.That((stored.Agent, stored.Project, stored.Thread), Is.EqualTo(("Projet", "Kazo OS", thread)));
            Assert.That((claudeTasks!.Started[0].Request.Topic, claudeTasks.Started[0].Request.Folder), Is.EqualTo(((string?)null, "/projets/kazo-os")));
        });
    }

    // ----- Spoken in the thread of a subject, and the agent chosen there (ADR 0026, sections 4 and 7) -----

    [Test]
    [Property(WithAgents, "yes")]
    public async Task Pour_la_tache_trois_said_in_the_thread_of_a_subject_answers_that_task_without_the_prefix()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        var thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", "branch:pilote-reseau");

        await Bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Click) { Thread = thread });
        var turn = Published<TurnStarted>().Last().Turn;
        await SpeakAnswerAsync(turn, "Pour la tâche trois, oui, on fait comme ça.");

        var stored = journal.Turns.Single();
        Assert.Multiple(() =>
        {
            Assert.That(stored.Request, Is.EqualTo("oui, on fait comme ça."));
            Assert.That(stored.Thread, Is.EqualTo(thread with { Task = "task-7", TaskLabel = "T3", TaskTitle = "Écrire le pilote" }));
            Assert.That((stored.Agent, stored.Input), Is.EqualTo(("Projet", TurnInput.Voice)), "In a project the agent of the project answers, by voice too.");
            Assert.That(client.Calls.Single().Options?.Instructions, Does.Contain("en réponse à sa tâche T3, dont le titre est : « Écrire le pilote »."));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task A_task_the_subject_does_not_have_leaves_the_whole_sentence_to_the_subject_and_a_turn_spoken_elsewhere_has_no_thread()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        var thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", "branch:pilote-reseau");

        await Bus.PublishAsync<AssistantInput>(new ActivationRequested(ActivationSource.Click) { Thread = thread });
        var first = Published<TurnStarted>().Last().Turn;
        await Bus.PublishAsync<AssistantInput>(new UtteranceEnded(first));
        await SpeakAnswerAsync(first, "Pour la tâche 9, on arrête.");
        var turn = await StartSpokenTurnAsync();
        await SpeakAnswerAsync(turn, "Pour la tâche trois, on arrête.");

        Assert.Multiple(() =>
        {
            Assert.That((journal.Turns[0].Request, journal.Turns[0].Thread), Is.EqualTo(("Pour la tâche 9, on arrête.", thread)));
            Assert.That((journal.Turns[1].Request, journal.Turns[1].Thread), Is.EqualTo(("Pour la tâche trois, on arrête.", (Kazo.Jarvis.Kernel.Conversation.ThreadAddress?)null)));
        });
    }

    [Test]
    [Property(WithAgents, "yes")]
    public async Task The_agent_chosen_in_the_thread_answers_in_place_of_the_agent_of_the_project_and_an_unknown_one_changes_nothing()
    {
        RegisterClockAndSearch();
        await CreateKazoOsAsync();
        var thread = new Kazo.Jarvis.Kernel.Conversation.ThreadAddress("kazo-os", "branch:pilote-reseau");

        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Cherche la documentation du pilote.") { Thread = thread with { Agent = "web" } });
        await TurnStoredAsync();
        await Bus.PublishAsync<AssistantInput>(new TextSubmitted("Et maintenant ?") { Thread = thread with { Agent = "parti" } });
        await TurnStoredAsync();

        Assert.Multiple(() =>
        {
            Assert.That(journal.Turns[0].Agent, Is.EqualTo("Web"));
            Assert.That(journal.Turns[0].Thread, Is.EqualTo(thread with { Agent = "web" }));
            Assert.That(journal.Turns[1].Agent, Is.EqualTo("Projet"));
        });
    }
}
