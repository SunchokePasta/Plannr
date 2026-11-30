using Microsoft.Extensions.Configuration;
using Plannr.Data.Options;
using Plannr.Data.Repositories;
using Plannr.Services.Options;

namespace Plannr.Tests.Data;

/// <summary>R3: invite codes and the group settings.</summary>
public sealed class InviteCodesTests
{
    [Fact]
    public void ACode_IsEightCharacters_WithoutLookAlikes()
    {
        var codes = Enumerable.Range(0, 500).Select(_ => InviteCodes.NewCode()).ToList();

        Assert.All(codes, code =>
        {
            Assert.Equal(8, code.Length);
            Assert.All(code, c => Assert.Contains(c, InviteCodes.Characters));
        });
        Assert.DoesNotContain(InviteCodes.Characters, c => "0O1IL".Contains(c));
        Assert.Equal(31, InviteCodes.Characters.Length);
    }

    [Fact]
    public void Codes_AreDifferentEachTime() =>
        Assert.Equal(500, Enumerable.Range(0, 500).Select(_ => InviteCodes.NewCode()).Distinct().Count());

    [Theory]
    [InlineData("k7qm3x2z", "K7QM3X2Z")]
    [InlineData(" K7QM 3X2Z ", "K7QM3X2Z")]
    [InlineData("K7QM-3X2Z", "K7QM3X2Z")]
    public void ATypedCode_IsReadAsItsStored(string typed, string stored) =>
        Assert.Equal(stored, InviteCodes.Normalise(typed));

    [Fact]
    public void TheGroupSettings_DefaultTo50People_And10JoinsRefilledEachMinute()
    {
        var options = new ConfigurationBuilder().Build().GetValidated<GroupOptions>(GroupOptions.SectionName);

        Assert.Equal((50, 10, 60), (options.MaxMembers, options.JoinAllowance, options.JoinRefillSeconds));
    }

    [Theory]
    [InlineData("MaxMembers", "1")]
    [InlineData("MaxMembers", "501")]
    [InlineData("JoinAllowance", "0")]
    [InlineData("JoinRefillSeconds", "3601")]
    public void ASettingOutOfRange_StopsTheServerStarting(string name, string value)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new($"Groups:{name}", value)])
            .Build();

        var refused = Assert.Throws<InvalidOperationException>(() => configuration.GetValidated<GroupOptions>(GroupOptions.SectionName));
        Assert.Contains($"Groups:{name}", refused.Message);
    }
}
