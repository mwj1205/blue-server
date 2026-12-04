using blueServer.Domain.Entities;
using blueServer.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace blueServer.Game.Tests.Infrastructure;

public sealed class CharacterGachaModelConfigurationTests
{
    [Fact]
    public void Record_UsesUniquePlayerRequestAndGrantedCharacterIndexes()
    {
        using var db = CreateDbContext();
        var entity = db.Model.FindEntityType(typeof(CharacterGachaRecord))!;
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(["PlayerId", "RequestId"]));
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(["OwnedCharacterId"]));
        Assert.Contains(entity.GetIndexes(), index =>
            index.Properties.Select(property => property.Name).SequenceEqual(["PlayerId", "ProcessedAt", "Id"]));
        Assert.False(entity.FindProperty(nameof(CharacterGachaRecord.CharacterName))!.IsNullable);
    }

    [Fact]
    public void Record_RestrictsDeletionOfReferencedPlayerCharacterAndTemplate()
    {
        using var db = CreateDbContext();
        var entity = db.Model.FindEntityType(typeof(CharacterGachaRecord))!;
        var keys = entity.GetForeignKeys().ToArray();
        Assert.Equal(3, keys.Length);
        Assert.All(keys, key => Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior));
        var granted = Assert.Single(keys, key => key.PrincipalEntityType.ClrType == typeof(OwnedCharacter));
        Assert.True(granted.IsUnique);
        Assert.True(granted.IsRequired);
        Assert.Contains(keys, key => key.PrincipalEntityType.ClrType == typeof(Player));
        Assert.Contains(keys, key => key.PrincipalEntityType.ClrType == typeof(CharacterTemplate));
    }

    [Fact]
    public void Add_RecordTracksUnsavedCharacterAndLinksTemporaryGeneratedIdWithoutSaving()
    {
        using var db = CreateDbContext();
        var template = new CharacterTemplate { Id = 1001, Name = "Test", Rarity = 3 };
        var character = OwnedCharacter.Create(1, template);
        var record = CharacterGachaRecord.Create(1, Guid.NewGuid(), character, template, 100, 400, DateTime.UtcNow);
        db.CharacterGachaRecords.Add(record);

        Assert.Equal(EntityState.Added, db.Entry(character).State);
        Assert.Equal(EntityState.Added, db.Entry(record).State);
        var characterId = db.Entry(character).Property(item => item.Id);
        var recordCharacterId = db.Entry(record).Property(item => item.OwnedCharacterId);
        Assert.True(characterId.IsTemporary);
        Assert.Equal(characterId.CurrentValue, recordCharacterId.CurrentValue);
        Assert.Same(character, record.OwnedCharacter);
        // 연결이나 SaveChanges 없이 EF 추적·관계 연결만 검증한다.
        Assert.Equal(2, db.ChangeTracker.Entries().Count());
    }

    private static GameDbContext CreateDbContext() => new(new DbContextOptionsBuilder<GameDbContext>()
        .UseNpgsql("Host=localhost;Database=model_only;Username=unused;Password=unused").Options);
}
