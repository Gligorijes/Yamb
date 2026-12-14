using Yamb.Application.DTOs;
using Yamb.Application.Models;
using Yamb.Domain.Enums;

namespace Yamb.Application.Interfaces;

public interface IBotAdvisor
{
    BotDifficulty Difficulty { get; set; }

    AvailableMoveDto? ChooseMove(GameDto game, IReadOnlyList<AvailableMoveDto> moves);

    IReadOnlyList<int> ChooseDiceToHold(GameDto game, IReadOnlyList<AvailableMoveDto> moves);

    bool ShouldFinishTurn(GameDto game, IReadOnlyList<AvailableMoveDto> moves);

    Row? ChooseAnnouncement(
        GameDto game,
        IReadOnlyList<AvailableMoveDto> moves,
        IReadOnlyList<AvailableMoveDto> candidates);
}
