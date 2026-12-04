using blueServer.Domain.Entities;
using Xunit;

namespace blueServer.Game.Tests.Domain;

public sealed class CharacterGachaRecordTests
{
    private static readonly DateTime ProcessedAt = new(2026, 12, 2, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_PreservesConfirmedResultAndReferencesUnsavedGrantedCharacter()
    {
        var template = Template();
        var character = OwnedCharacter.Create(1, template);
        var requestId = Guid.NewGuid();
        var record = CharacterGachaRecord.Create(1, requestId, character, template, 100, 400, ProcessedAt);

        Assert.Equal(1, record.PlayerId);
        Assert.Equal(requestId, record.RequestId);
        Assert.Equal(0, record.OwnedCharacterId);
        Assert.Same(character, record.OwnedCharacter);
        Assert.Equal(1001, record.CharacterTemplateId);
        Assert.Equal("Test character", record.CharacterName);
        Assert.Equal(3, record.Rarity);
        Assert.Equal(100, record.CostGem);
        Assert.Equal(400, record.RemainingGem);
        Assert.Equal(ProcessedAt, record.ProcessedAt);

        template.Name = "Changed name";
        template.Rarity = 1;
        Assert.Equal("Test character", record.CharacterName);
        Assert.Equal(3, record.Rarity);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(1, 2147483646)]
    public void Create_AcceptsValidCurrencyBoundaries(int cost, int remaining)
    {
        var template = Template();
        var record = CharacterGachaRecord.Create(
            1, Guid.NewGuid(), OwnedCharacter.Create(1, template), template, cost, remaining, ProcessedAt);
        Assert.Equal(remaining, record.RemainingGem);
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(-1, 400)]
    [InlineData(100, -1)]
    [InlineData(100, 2147483647)]
    public void Create_RejectsInvalidCurrencySnapshot(int cost, int remaining)
    {
        var template = Template();
        Assert.Throws<ArgumentOutOfRangeException>(() => CharacterGachaRecord.Create(
            1, Guid.NewGuid(), OwnedCharacter.Create(1, template), template, cost, remaining, ProcessedAt));
    }

    [Fact]
    public void Create_RejectsMissingRequestIdentityAndNonUtcTime()
    {
        var template = Template();
        var character = OwnedCharacter.Create(1, template);
        Assert.Throws<ArgumentException>(() => CharacterGachaRecord.Create(
            1, Guid.Empty, character, template, 100, 400, ProcessedAt));
        Assert.Throws<ArgumentOutOfRangeException>(() => CharacterGachaRecord.Create(
            0, Guid.NewGuid(), character, template, 100, 400, ProcessedAt));
        foreach (var kind in new[] { DateTimeKind.Local, DateTimeKind.Unspecified })
        {
            Assert.Throws<ArgumentException>(() => CharacterGachaRecord.Create(
                1, Guid.NewGuid(), character, template, 100, 400, DateTime.SpecifyKind(ProcessedAt, kind)));
        }
    }

    [Fact]
    public void Create_RejectsMismatchedPlayerOrCharacterTemplate()
    {
        var template = Template();
        var character = OwnedCharacter.Create(1, template);
        Assert.Throws<ArgumentException>(() => CharacterGachaRecord.Create(
            2, Guid.NewGuid(), character, template, 100, 400, ProcessedAt));
        template.Id = 1002;
        Assert.Throws<ArgumentException>(() => CharacterGachaRecord.Create(
            1, Guid.NewGuid(), character, template, 100, 400, ProcessedAt));
    }

    [Fact]
    public void Create_RejectsInvalidDefinitionAndNullArguments()
    {
        var template = Template();
        var character = OwnedCharacter.Create(1, template);
        Assert.Throws<ArgumentNullException>(() => CharacterGachaRecord.Create(
            1, Guid.NewGuid(), null!, template, 100, 400, ProcessedAt));
        Assert.Throws<ArgumentNullException>(() => CharacterGachaRecord.Create(
            1, Guid.NewGuid(), character, null!, 100, 400, ProcessedAt));
        template.Name = " ";
        Assert.Throws<ArgumentException>(() => CharacterGachaRecord.Create(
            1, Guid.NewGuid(), character, template, 100, 400, ProcessedAt));
        template.Name = "Test character";
        template.Rarity = 0;
        Assert.Throws<ArgumentException>(() => CharacterGachaRecord.Create(
            1, Guid.NewGuid(), character, template, 100, 400, ProcessedAt));
    }

    private static CharacterTemplate Template() => new() { Id = 1001, Name = "Test character", Rarity = 3 };
}
