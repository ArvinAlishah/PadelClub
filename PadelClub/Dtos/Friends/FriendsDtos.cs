using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace PadelClub.Dtos;

public record FriendDto(int PlayerProfileId, string Name, string? AvatarUrl, PlayerSkillLevel? SkillLevel);
public record FriendRequestDto(int Id, FriendDto Player, bool IsIncoming);

public sealed class FriendRequestCreateDto
{
    public int PlayerProfileId { get; set; }
}
