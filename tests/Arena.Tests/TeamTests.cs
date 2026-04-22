using Arena.Core.Players;

namespace Arena.Tests;

public sealed class TeamTests
{
    [Fact]
    public void TeamConstructor_WhenRolesAreNotOneMeleeAndOneRanged_ThrowsArgumentException()
    {
        var meleeOne = new PlayerSlot(new UserProfile(Guid.NewGuid(), "MeleeOne"), RoleType.Melee, "slash");
        var meleeTwo = new PlayerSlot(new UserProfile(Guid.NewGuid(), "MeleeTwo"), RoleType.Melee, "smash");

        Assert.Throws<ArgumentException>(() => new Team(Guid.NewGuid(), "Broken Team", new[] { meleeOne, meleeTwo }));
    }
}