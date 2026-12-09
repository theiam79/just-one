using Party.Core;
using static Party.NahMate.Tests.TestGame;

namespace Party.NahMate.Tests;

public class GameFlowTests
{
    [Test]
    public async Task Starting_deals_chips_sets_nine_aside_and_flips_the_first_card()
    {
        var room = Lobby(4);
        room.StartGame(Alice);

        await Assert.That(room.Phase).IsEqualTo(NahMatePhase.Playing);
        await Assert.That(room.Order.Count).IsEqualTo(4);
        await Assert.That(room.StartingChips).IsEqualTo(11);
        await Assert.That(room.CurrentCard).IsNotNull();
        await Assert.That(room.CardsLeft).IsEqualTo(23);   // 24 in play, one of them face up
        await Assert.That(room.Pot).IsEqualTo(0);
        await Assert.That(room.TurnId).IsEqualTo(Alice);
        foreach (var id in room.Order)
        {
            await Assert.That(ChipsOf(room, id)).IsEqualTo(11);
        }
    }

    [Test]
    [Arguments(6, 9)]
    [Arguments(7, 7)]
    public async Task Bigger_tables_get_fewer_chips(int players, int chips)
    {
        var room = Started(players);

        await Assert.That(ChipsOf(room, Alice)).IsEqualTo(chips);
    }

    [Test]
    public async Task It_needs_three_players()
    {
        var room = Lobby(2);

        await Assert.That(() => room.StartGame(Alice)).Throws<GameRuleException>();
    }

    [Test]
    public async Task It_seats_seven()
    {
        var room = Lobby(7);

        await Assert.That(() => room.Join(Hank, "Hank")).Throws<GameRuleException>();
    }

    [Test]
    public async Task Only_the_host_starts()
    {
        var room = Lobby(3);

        await Assert.That(() => room.StartGame(Bob)).Throws<GameRuleException>();
    }

    [Test]
    public async Task Saying_nah_costs_a_chip_and_passes_the_card_on()
    {
        var room = Started(3, 20, 21);

        room.Pass(Alice);

        await Assert.That(ChipsOf(room, Alice)).IsEqualTo(10);
        await Assert.That(room.Pot).IsEqualTo(1);
        await Assert.That(room.TurnId).IsEqualTo(Bob);
        await Assert.That(room.CurrentCard).IsEqualTo(20);
    }

    [Test]
    public async Task The_turn_wraps_round_the_table()
    {
        var room = Started(3, 20, 21);

        room.Pass(Alice);
        room.Pass(Bob);
        room.Pass(Carol);

        await Assert.That(room.TurnId).IsEqualTo(Alice);
        await Assert.That(room.Pot).IsEqualTo(3);
    }

    [Test]
    public async Task Taking_collects_the_pot_and_the_taker_decides_on_the_next_card()
    {
        var room = Started(3, 20, 21, 22);
        room.Pass(Alice);
        room.Pass(Bob);

        room.Take(Carol);

        await Assert.That(room.CardsOf(Carol)).IsEquivalentTo([20]);
        await Assert.That(ChipsOf(room, Carol)).IsEqualTo(13);
        await Assert.That(room.Pot).IsEqualTo(0);
        await Assert.That(room.CurrentCard).IsEqualTo(21);
        await Assert.That(room.TurnId).IsEqualTo(Carol);
        await Assert.That(room.LastTake).IsEqualTo(new TakenCard(Carol, 20, 2));
    }

    [Test]
    public async Task Out_of_chips_you_have_to_take_it()
    {
        var room = Started(3, 20, 21);
        for (var i = 0; i < 11; i++)
        {
            room.Pass(Alice);
            room.Pass(Bob);
            room.Pass(Carol);
        }

        await Assert.That(ChipsOf(room, Alice)).IsEqualTo(0);
        await Assert.That(() => room.Pass(Alice)).Throws<GameRuleException>();

        room.Take(Alice);
        await Assert.That(ChipsOf(room, Alice)).IsEqualTo(33);
    }

    [Test]
    public async Task Only_the_player_deciding_can_move()
    {
        var room = Started(3, 20, 21);

        await Assert.That(() => room.Take(Bob)).Throws<GameRuleException>();
        await Assert.That(() => room.Pass(Bob)).Throws<GameRuleException>();
    }

    [Test]
    public async Task The_last_card_taken_ends_the_game_and_ranks_the_table()
    {
        var room = Started(3, 20, 21, 30);
        room.Take(Alice);           // 20
        room.Pass(Alice);
        room.Take(Bob);             // 21 + 1 chip
        room.Pass(Bob);
        room.Pass(Carol);
        room.Take(Alice);           // 30 + 2 chips

        await Assert.That(room.Phase).IsEqualTo(NahMatePhase.GameOver);
        await Assert.That(room.CurrentCard).IsNull();
        await Assert.That(room.TurnId).IsNull();

        // Carol: no cards, 10 chips → -10. Bob: 21 - 11 = 10. Alice: 50 - 12 = 38.
        var s = room.Standings;
        await Assert.That(s.Select(x => x.Id)).IsEquivalentTo([Carol, Bob, Alice]);
        await Assert.That(s[0].Score).IsEqualTo(-10);
        await Assert.That(s[1].Score).IsEqualTo(10);
        await Assert.That(s[2]).IsEqualTo(s[2] with { Place = 3, Score = 38, CardPoints = 50, Chips = 12 });
    }

    [Test]
    public async Task Runs_score_only_their_lowest_card_at_the_end()
    {
        var room = Started(3, 22, 23, 24);
        room.Take(Alice);
        room.Take(Alice);
        room.Take(Alice);

        await Assert.That(room.Standings.Single(s => s.Id == Alice).CardPoints).IsEqualTo(22);
    }

    [Test]
    public async Task Moves_after_the_end_are_refused()
    {
        var room = Started(3, 20);
        room.Take(Alice);

        await Assert.That(() => room.Take(Alice)).Throws<GameRuleException>();
        await Assert.That(() => room.Pass(Alice)).Throws<GameRuleException>();
    }

    [Test]
    public async Task Play_again_goes_back_to_an_empty_lobby()
    {
        var room = Started(3, 20);
        room.Take(Alice);

        room.PlayAgain(Alice);

        await Assert.That(room.Phase).IsEqualTo(NahMatePhase.Lobby);
        await Assert.That(room.Standings).IsEmpty();
        await Assert.That(room.RemovedCards).IsEmpty();
        await Assert.That(room.CardsOf(Alice)).IsEmpty();
        await Assert.That(room.SecretsFor(Alice).Chips).IsNull();
        await Assert.That(room.LastTake).IsNull();
    }

    [Test]
    public async Task A_new_game_starts_fresh()
    {
        var room = Lobby(3, Deck(20));
        room.StartGame(Alice);
        room.Take(Alice);
        room.PlayAgain(Alice);

        room.StartGame(Alice);

        await Assert.That(room.CardsOf(Alice)).IsEmpty();
        await Assert.That(ChipsOf(room, Alice)).IsEqualTo(11);
        await Assert.That(room.CurrentCard).IsEqualTo(20);
    }
}
