/***
  * File: GameDbContext.cs
  * Role: DB 연결
          테이블 관리
          쿼리 실행
          변경 사항 저장
***/

using blueServer.Domain.Entities;
using blueServer.Domain.Currencies;
using Microsoft.EntityFrameworkCore;

namespace blueServer.Infrastructure;

public class GameDbContext : DbContext
{
    public GameDbContext(DbContextOptions<GameDbContext> options) : base(options)
    {
    }

    public DbSet<Player> Players => Set<Player>();
    public DbSet<OwnedCharacter> OwnedCharacters => Set<OwnedCharacter>();
    public DbSet<CharacterTemplate> CharacterTemplates => Set<CharacterTemplate>();
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<PartySlot> PartySlots => Set<PartySlot>();
    public DbSet<StageTemplate> StageTemplates => Set<StageTemplate>();
    public DbSet<StageClearRecord> StageClearRecords => Set<StageClearRecord>();
    public DbSet<RewardGrantRecord> RewardGrantRecords => Set<RewardGrantRecord>();
    public DbSet<RewardGrantItem> RewardGrantItems => Set<RewardGrantItem>();
    public DbSet<CurrencyChangeLog> CurrencyChangeLogs => Set<CurrencyChangeLog>();
    public DbSet<Mail> Mails => Set<Mail>();
    public DbSet<MailAttachment> MailAttachments => Set<MailAttachment>();
    public DbSet<MailItemAttachment> MailItemAttachments =>
        Set<MailItemAttachment>();
    public DbSet<MailClaimRecord> MailClaimRecords => Set<MailClaimRecord>();
    public DbSet<MailClaimRecordItem> MailClaimRecordItems => Set<MailClaimRecordItem>();
    public DbSet<MailClaimAllRecord> MailClaimAllRecords => Set<MailClaimAllRecord>();
    public DbSet<MailClaimAllRecordEntry> MailClaimAllRecordEntries => Set<MailClaimAllRecordEntry>();
    public DbSet<ItemTemplate> ItemTemplates => Set<ItemTemplate>();
    public DbSet<PlayerItem> PlayerItems => Set<PlayerItem>();
    public DbSet<InventoryItemChangeLog> InventoryItemChangeLogs =>
        Set<InventoryItemChangeLog>();
    public DbSet<InventoryGrantRecord> InventoryGrantRecords =>
        Set<InventoryGrantRecord>();
    public DbSet<InventoryGrantRecordItem> InventoryGrantRecordItems =>
        Set<InventoryGrantRecordItem>();
    public DbSet<CurrencyBoxUseRecord> CurrencyBoxUseRecords => Set<CurrencyBoxUseRecord>();
    public DbSet<CharacterGachaRecord> CharacterGachaRecords => Set<CharacterGachaRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Player>(entity =>
        {
            entity.HasIndex(player => player.Nickname)
                .IsUnique();

            entity.Property(player => player.Version)
                .IsRowVersion();
        });

        modelBuilder.Entity<OwnedCharacter>()
            .Property(character => character.Version)
            .IsRowVersion();

        modelBuilder.Entity<Party>(entity =>
        {
            entity.HasIndex(party => new
            {
                party.PlayerId,
                party.PartyNo
            })
                .IsUnique();

            entity.HasMany(party => party.Slots)
                .WithOne(slot => slot.Party)
                .HasForeignKey(slot => slot.PartyId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PartySlot>(entity =>
        {
            entity.HasIndex(slot => new
            {
                slot.PartyId,
                slot.SlotIndex
            })
                .IsUnique();

            entity.HasIndex(slot => new
            {
                slot.PartyId,
                slot.OwnedCharacterId
            })
                .IsUnique();

            entity.HasOne(slot => slot.OwnedCharacter)
                .WithMany()
                .HasForeignKey(slot => slot.OwnedCharacterId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StageTemplate>(entity =>
        {
            entity.HasIndex(stage => stage.Name)
                .IsUnique();

            entity.HasData(
                new StageTemplate
                {
                    Id = 1,
                    Name = "1-1",
                    RewardGold = 100,
                    RewardGem = 10
                });
        });

        modelBuilder.Entity<StageClearRecord>(entity =>
        {
            entity.HasIndex(record => new
            {
                record.PlayerId,
                record.StageTemplateId
            })
                .IsUnique();

            entity.Property(record => record.Version)
                .IsRowVersion();

            entity.HasOne(record => record.StageTemplate)
                .WithMany(stage => stage.ClearRecords)
                .HasForeignKey(record => record.StageTemplateId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RewardGrantRecord>(entity =>
        {
            // Player별 Request ID 중복 방지를 통한 보상 지급 멱등성 보장
            entity.HasIndex(record => new
            {
                record.PlayerId,
                record.RequestId
            })
                .IsUnique();

            entity.Property(record => record.Reason)
                .HasMaxLength(RewardGrantRecord.MaxReasonLength);

            entity.HasOne(record => record.Player)
                .WithMany()
                .HasForeignKey(record => record.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(record => record.Items)
                .WithOne(item => item.RewardGrantRecord)
                .HasForeignKey(item => item.RewardGrantRecordId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RewardGrantItem>(entity =>
        {
            // 지급 이력에는 RewardType별로 합산된 Snapshot 한 건만 저장
            entity.HasIndex(item => new
            {
                item.RewardGrantRecordId,
                item.Type
            })
                .IsUnique();

            entity.Property(item => item.Type)
                .HasConversion<int>();
        });

        modelBuilder.Entity<CurrencyChangeLog>(entity =>
        {
            entity.Property(change => change.CurrencyType)
                .HasConversion<int>();

            entity.Property(change => change.ReasonType)
                .HasConversion<int>();

            entity.Property(change => change.SourceId)
                .HasMaxLength(CurrencyChangeLog.MaxSourceIdLength);

            // 동일 업무 요청에서 Currency별 이력 중복 생성 방지
            entity.HasIndex(change => new
            {
                change.PlayerId,
                change.RequestId,
                change.CurrencyType
            })
                .IsUnique();

            // Player의 최신 재화 변경 이력 조회 지원
            entity.HasIndex(change => new
            {
                change.PlayerId,
                change.CreatedAt,
                change.Id
            });

            entity.HasOne(change => change.Player)
                .WithMany()
                .HasForeignKey(change => change.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(change => change.RewardGrantRecord)
                .WithMany()
                .HasForeignKey(change => change.RewardGrantRecordId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_CurrencyChangeLogs_CurrencyType_Valid",
                    "\"CurrencyType\" IN (1, 2)");
                table.HasCheckConstraint(
                    "CK_CurrencyChangeLogs_Delta_NotZero",
                    "\"Delta\" <> 0");
                table.HasCheckConstraint(
                    "CK_CurrencyChangeLogs_BalanceBefore_NonNegative",
                    "\"BalanceBefore\" >= 0");
                table.HasCheckConstraint(
                    "CK_CurrencyChangeLogs_BalanceAfter_NonNegative",
                    "\"BalanceAfter\" >= 0");
                table.HasCheckConstraint(
                    "CK_CurrencyChangeLogs_Balance_Consistent",
                    "\"BalanceAfter\" = \"BalanceBefore\" + \"Delta\"");
                table.HasCheckConstraint(
                    "CK_CurrencyChangeLogs_ReasonType_Valid",
                    "\"ReasonType\" IN (1, 2, 3, 4, 5, 6, 7, 8, 9)");
                table.HasCheckConstraint(
                    "CK_CurrencyChangeLogs_SourceId_NotEmpty",
                    "length(btrim(\"SourceId\")) > 0");
            });
        });

        modelBuilder.Entity<InventoryItemChangeLog>(entity =>
        {
            entity.Property(change => change.ReasonType)
                .HasConversion<int>();

            entity.Property(change => change.SourceId)
                .HasMaxLength(InventoryItemChangeLog.MaxSourceIdLength);

            // 같은 업무 요청에서 ItemTemplate별 이력 중복 생성 방지
            entity.HasIndex(change => new
            {
                change.PlayerId,
                change.RequestId,
                change.ItemTemplateId
            })
                .IsUnique();

            // Player의 최신 Inventory 변경 이력 조회 지원
            entity.HasIndex(change => new
            {
                change.PlayerId,
                change.CreatedAt,
                change.Id
            });

            entity.HasOne(change => change.Player)
                .WithMany()
                .HasForeignKey(change => change.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(change => change.ItemTemplate)
                .WithMany()
                .HasForeignKey(change => change.ItemTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_InventoryItemChangeLogs_Delta_NotZero",
                    "\"Delta\" <> 0");
                table.HasCheckConstraint(
                    "CK_InventoryItemChangeLogs_QuantityBefore_Range",
                    "\"QuantityBefore\" BETWEEN 0 AND 999999");
                table.HasCheckConstraint(
                    "CK_InventoryItemChangeLogs_QuantityAfter_Range",
                    "\"QuantityAfter\" BETWEEN 0 AND 999999");
                table.HasCheckConstraint(
                    "CK_InventoryItemChangeLogs_Quantity_Consistent",
                    "\"QuantityAfter\" = \"QuantityBefore\" + \"Delta\"");
                table.HasCheckConstraint(
                    "CK_InventoryItemChangeLogs_ReasonType_Valid",
                    "\"ReasonType\" IN (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)");
                table.HasCheckConstraint(
                    "CK_InventoryItemChangeLogs_SourceId_NotEmpty",
                    "length(btrim(\"SourceId\")) > 0");
                table.HasCheckConstraint(
                    "CK_InventoryItemChangeLogs_RequestId_NotEmpty",
                    "\"RequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
            });
        });

        modelBuilder.Entity<CharacterGachaRecord>(entity =>
        {
            entity.Property(record => record.CharacterName).IsRequired();
            entity.HasIndex(record => new { record.PlayerId, record.RequestId }).IsUnique();
            entity.HasIndex(record => new { record.PlayerId, record.ProcessedAt, record.Id });

            entity.HasOne(record => record.Player)
                .WithMany()
                .HasForeignKey(record => record.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(record => record.OwnedCharacter)
                .WithOne()
                .HasForeignKey<CharacterGachaRecord>(record => record.OwnedCharacterId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<CharacterTemplate>()
                .WithMany()
                .HasForeignKey(record => record.CharacterTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            // 완료 결과는 갱신하지 않으며 중복 INSERT는 Unique Index로 제어한다.
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_CharacterGachaRecords_RequestId_NotEmpty",
                    "\"RequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("CK_CharacterGachaRecords_CharacterName_NotEmpty",
                    "length(btrim(\"CharacterName\")) > 0");
                table.HasCheckConstraint("CK_CharacterGachaRecords_Rarity_Positive", "\"Rarity\" > 0");
                table.HasCheckConstraint("CK_CharacterGachaRecords_CostGem_Positive", "\"CostGem\" > 0");
                table.HasCheckConstraint("CK_CharacterGachaRecords_RemainingGem_NonNegative", "\"RemainingGem\" >= 0");
                table.HasCheckConstraint("CK_CharacterGachaRecords_BalanceBefore_Range",
                    "\"RemainingGem\"::bigint + \"CostGem\" <= 2147483647");
            });
        });

        modelBuilder.Entity<CurrencyBoxUseRecord>(entity =>
        {
            entity.Property(record => record.CurrencyType).HasConversion<int>();

            entity.HasIndex(record => new { record.PlayerId, record.RequestId }).IsUnique();
            // 하나의 내부 지급 요청이 여러 상자 사용 결과에 연결되지 않도록 한다.
            entity.HasIndex(record => new { record.PlayerId, record.RewardRequestId }).IsUnique();
            entity.HasIndex(record => new { record.PlayerId, record.ProcessedAt, record.Id });

            entity.HasOne(record => record.Player)
                .WithMany()
                .HasForeignKey(record => record.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(record => record.ItemTemplate)
                .WithMany()
                .HasForeignKey(record => record.ItemTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            // 완료 후 갱신하지 않는 결과 기록이다. 중복 INSERT는 Unique Index로 제어한다.
            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_RequestId_NotEmpty",
                    "\"RequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_RewardRequestId_NotEmpty",
                    "\"RewardRequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_UsedQuantity_Range",
                    "\"UsedQuantity\" BETWEEN 1 AND 999999");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_QuantityAfter_Range",
                    "\"QuantityAfter\" BETWEEN 0 AND 999999");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_QuantityBefore_Range",
                    "\"UsedQuantity\"::bigint + \"QuantityAfter\" <= 999999");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_CurrencyType_Valid",
                    "\"CurrencyType\" IN (1, 2)");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_GrantedAmount_Positive",
                    "\"GrantedAmount\" > 0");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_CurrentBalances_NonNegative",
                    "\"CurrentGold\" >= 0 AND \"CurrentGem\" >= 0");
                table.HasCheckConstraint(
                    "CK_CurrencyBoxUseRecords_RewardBalance_Consistent",
                    "(\"CurrencyType\" = 1 AND \"CurrentGold\" >= \"GrantedAmount\") OR " +
                    "(\"CurrencyType\" = 2 AND \"CurrentGem\" >= \"GrantedAmount\")");
            });
        });

        modelBuilder.Entity<InventoryGrantRecord>(entity =>
        {
            // Player별 Request ID 하나가 하나의 완료된 Inventory 지급만 식별
            entity.HasIndex(record => new
            {
                record.PlayerId,
                record.RequestId
            })
                .IsUnique();

            entity.Property(record => record.PayloadHash)
                .HasMaxLength(InventoryGrantRecord.PayloadHashLength)
                .IsFixedLength();

            entity.HasOne(record => record.Player)
                .WithMany()
                .HasForeignKey(record => record.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(record => record.Mail)
                .WithMany()
                .HasForeignKey(record => record.MailId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasMany(record => record.Items)
                .WithOne(item => item.InventoryGrantRecord)
                .HasForeignKey(item => item.InventoryGrantRecordId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName(
                    "FK_InventoryGrantRecordItems_InventoryGrantRecords");

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_InventoryGrantRecords_RequestId_NotEmpty",
                    "\"RequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint(
                    "CK_InventoryGrantRecords_PayloadHash_Length",
                    $"length(\"PayloadHash\") = {InventoryGrantRecord.PayloadHashLength}");
            });
        });

        modelBuilder.Entity<InventoryGrantRecordItem>(entity =>
        {
            // 완료된 지급 하나에는 ItemTemplate별 결과 Snapshot 한 건만 저장
            entity.HasIndex(item => new
            {
                item.InventoryGrantRecordId,
                item.ItemTemplateId
            })
                .IsUnique()
                .HasDatabaseName(
                    "UX_InventoryGrantRecordItems_RecordId_ItemTemplateId");

            entity.HasOne(item => item.ItemTemplate)
                .WithMany()
                .HasForeignKey(item => item.ItemTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_InventoryGrantRecordItems_RequestedQuantity_Positive",
                    "\"RequestedQuantity\" > 0");
                table.HasCheckConstraint(
                    "CK_InventoryGrantRecordItems_AppliedQuantity_NonNegative",
                    "\"AppliedQuantity\" >= 0");
                table.HasCheckConstraint(
                    "CK_InventoryGrantRecordItems_OverflowQuantity_NonNegative",
                    "\"OverflowQuantity\" >= 0");
                table.HasCheckConstraint(
                    "CK_InventoryGrantRecordItems_Quantity_Consistent",
                    "\"RequestedQuantity\" = \"AppliedQuantity\" + \"OverflowQuantity\"");
                table.HasCheckConstraint(
                    "CK_InventoryGrantRecordItems_QuantityAfter_Range",
                    "\"QuantityAfter\" BETWEEN \"AppliedQuantity\" AND 999999");
            });
        });

        modelBuilder.Entity<Mail>(entity =>
        {
            entity.Property(mail => mail.SourceType)
                .HasConversion<int>();

            entity.Property(mail => mail.SourceId)
                .HasMaxLength(Mail.MaxSourceIdLength);

            entity.Property(mail => mail.Title)
                .HasMaxLength(Mail.MaxTitleLength);

            entity.Property(mail => mail.Body)
                .HasMaxLength(Mail.MaxBodyLength);

            // Player Mail 목록의 최신순 조회 지원
            entity.HasIndex(mail => new
            {
                mail.PlayerId,
                mail.SentAt
            });

            // 동일 발송 출처의 재시도에 대한 Mail 중복 생성 방지
            entity.HasIndex(mail => new
            {
                mail.PlayerId,
                mail.SourceType,
                mail.SourceId
            })
                .IsUnique();

            // 동일 Mail의 동시 수령 갱신 충돌 감지
            entity.Property(mail => mail.Version)
                .IsRowVersion();

            entity.HasOne(mail => mail.Player)
                .WithMany()
                .HasForeignKey(mail => mail.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(mail => mail.Attachments)
                .WithOne(attachment => attachment.Mail)
                .HasForeignKey(attachment => attachment.MailId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(mail => mail.ItemAttachments)
                .WithOne(attachment => attachment.Mail)
                .HasForeignKey(attachment => attachment.MailId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_Mails_SourceType_Valid",
                    "\"SourceType\" IN (0, 1, 2, 3)");
                table.HasCheckConstraint(
                    "CK_Mails_SourceId_NotEmpty",
                    "length(btrim(\"SourceId\")) > 0");
                table.HasCheckConstraint(
                    "CK_Mails_ExpiresAt_After_SentAt",
                    "\"ExpiresAt\" IS NULL OR \"ExpiresAt\" > \"SentAt\"");
                table.HasCheckConstraint(
                    "CK_Mails_ReadAt_After_SentAt",
                    "\"ReadAt\" IS NULL OR \"ReadAt\" >= \"SentAt\"");
                table.HasCheckConstraint(
                    "CK_Mails_ClaimedAt_After_SentAt",
                    "\"ClaimedAt\" IS NULL OR \"ClaimedAt\" >= \"SentAt\"");
            });
        });

        modelBuilder.Entity<MailAttachment>(entity =>
        {
            // Mail에는 RewardType별로 합산된 Attachment Snapshot 한 건만 저장
            entity.HasIndex(attachment => new
            {
                attachment.MailId,
                attachment.Type
            })
                .IsUnique();

            entity.Property(attachment => attachment.Type)
                .HasConversion<int>();

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_MailAttachments_Amount_Positive",
                    "\"Amount\" > 0");
            });
        });

        modelBuilder.Entity<MailClaimRecord>(entity =>
        {
            // 같은 Player의 Request ID는 Mail이 달라도 하나의 수령 결과만 식별
            entity.HasIndex(record => new { record.PlayerId, record.RequestId })
                .IsUnique();

            entity.HasOne(record => record.Player)
                .WithMany()
                .HasForeignKey(record => record.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);

            // Mail 삭제로 재요청 결과가 유실되지 않도록 자동 연쇄 삭제 금지
            entity.HasOne(record => record.Mail)
                .WithMany()
                .HasForeignKey(record => record.MailId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(record => record.Items)
                .WithOne(item => item.MailClaimRecord)
                .HasForeignKey(item => item.MailClaimRecordId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_MailClaimRecords_RequestId_NotEmpty",
                    "\"RequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint(
                    "CK_MailClaimRecords_Gold_Range",
                    "\"GrantedGold\" >= 0 AND \"CurrentGold\" >= \"GrantedGold\"");
                table.HasCheckConstraint(
                    "CK_MailClaimRecords_Gem_Range",
                    "\"GrantedGem\" >= 0 AND \"CurrentGem\" >= \"GrantedGem\"");
                table.HasCheckConstraint(
                    "CK_MailClaimRecords_MailClaimedAt_Valid",
                    "\"MailClaimedAt\" IS NULL OR \"MailClaimedAt\" <= \"ProcessedAt\"");
            });
        });

        modelBuilder.Entity<MailClaimRecordItem>(entity =>
        {
            entity.HasIndex(item => new { item.MailClaimRecordId, item.ItemTemplateId })
                .IsUnique();

            entity.HasOne(item => item.ItemTemplate)
                .WithMany()
                .HasForeignKey(item => item.ItemTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_MailClaimRecordItems_GrantedQuantity_NonNegative",
                    "\"GrantedQuantity\" >= 0");
                table.HasCheckConstraint(
                    "CK_MailClaimRecordItems_RemainingQuantity_NonNegative",
                    "\"RemainingQuantity\" >= 0");
                table.HasCheckConstraint(
                    "CK_MailClaimRecordItems_QuantityAfter_Range",
                    $"\"QuantityAfter\" BETWEEN \"GrantedQuantity\" AND {ItemTemplate.InventoryMaxQuantity}");
            });
        });

        modelBuilder.Entity<MailClaimAllRecord>(entity =>
        {
            entity.HasIndex(record => new { record.PlayerId, record.RequestId })
                .IsUnique();

            entity.HasOne<Player>()
                .WithMany()
                .HasForeignKey(record => record.PlayerId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(record => record.Entries)
                .WithOne()
                .HasForeignKey(entry => entry.MailClaimAllRecordId)
                .OnDelete(DeleteBehavior.Cascade);

            // 외부에는 읽기 전용으로 노출하고 EF는 내부 컬렉션에 연결 항목을 채운다.
            entity.Navigation(record => record.Entries)
                .HasField("_entries")
                .UsePropertyAccessMode(PropertyAccessMode.Field);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_MailClaimAllRecords_RequestId_NotEmpty",
                    "\"RequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint(
                    "CK_MailClaimAllRecords_CurrentGold_NonNegative",
                    "\"CurrentGold\" >= 0");
                table.HasCheckConstraint(
                    "CK_MailClaimAllRecords_CurrentGem_NonNegative",
                    "\"CurrentGem\" >= 0");
            });
        });

        modelBuilder.Entity<MailClaimAllRecordEntry>(entity =>
        {
            entity.HasKey(entry => new { entry.MailClaimAllRecordId, entry.Position });

            // 개별 수령 기록 하나는 최대 한 일괄 결과에만 연결한다.
            entity.HasOne(entry => entry.MailClaimRecord)
                .WithOne()
                .HasForeignKey<MailClaimAllRecordEntry>(entry => entry.MailClaimRecordId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_MailClaimAllRecordEntries_Position_Range",
                    $"\"Position\" >= 0 AND \"Position\" < {MailClaimAllRecord.MaxMailCount}");
            });
        });

        modelBuilder.Entity<MailItemAttachment>(entity =>
        {
            entity.Property(attachment => attachment.ClaimedQuantity)
                .HasDefaultValue(0);

            // 잔여량은 원래 수량과 누적 수령량으로 계산하며 별도 저장하지 않음
            entity.Ignore(attachment => attachment.RemainingQuantity);

            // Mail 한 건에는 같은 ItemTemplate을 합산한 Snapshot 한 건만 저장
            entity.HasIndex(attachment => new
            {
                attachment.MailId,
                attachment.ItemTemplateId
            })
                .IsUnique();

            entity.HasOne(attachment => attachment.ItemTemplate)
                .WithMany()
                .HasForeignKey(attachment => attachment.ItemTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_MailItemAttachments_Quantity_Positive",
                    "\"Quantity\" > 0");
                table.HasCheckConstraint(
                    "CK_MailItemAttachments_ClaimedQuantity_Range",
                    "\"ClaimedQuantity\" BETWEEN 0 AND \"Quantity\"");
            });
        });

        modelBuilder.Entity<ItemTemplate>(entity =>
        {
            // 마스터 데이터 ID는 DB가 발급하지 않고 외부 데이터 정의에서 고정
            entity.Property(template => template.Id)
                .ValueGeneratedNever();

            entity.Property(template => template.Code)
                .HasMaxLength(ItemTemplate.MaxCodeLength);

            entity.HasIndex(template => template.Code)
                .IsUnique();

            entity.Property(template => template.NameKey)
                .HasMaxLength(ItemTemplate.MaxLocalizationKeyLength);

            entity.Property(template => template.DescriptionKey)
                .HasMaxLength(ItemTemplate.MaxLocalizationKeyLength);

            entity.Property(template => template.Type)
                .HasConversion<int>();

            entity.Property(template => template.IsActive)
                .HasDefaultValue(true);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_ItemTemplates_Code_NotEmpty",
                    "length(btrim(\"Code\")) > 0");
                table.HasCheckConstraint(
                    "CK_ItemTemplates_NameKey_NotEmpty",
                    "length(btrim(\"NameKey\")) > 0");
                table.HasCheckConstraint(
                    "CK_ItemTemplates_DescriptionKey_NotEmpty",
                    "length(btrim(\"DescriptionKey\")) > 0");
                table.HasCheckConstraint(
                    "CK_ItemTemplates_Type_Valid",
                    "\"Type\" IN (1, 2, 3, 4)");
                table.HasCheckConstraint(
                    "CK_ItemTemplates_MaxQuantity_Valid",
                    $"\"MaxQuantity\" = {ItemTemplate.InventoryMaxQuantity}");
            });
        });

        modelBuilder.Entity<PlayerItem>(entity =>
        {
            // 한 Player의 같은 Item Template은 수량 한 행으로 관리
            entity.HasIndex(item => new
            {
                item.PlayerId,
                item.ItemTemplateId
            })
                .IsUnique();

            entity.Property(item => item.Version)
                .IsRowVersion();

            entity.HasOne(item => item.Player)
                .WithMany()
                .HasForeignKey(item => item.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(item => item.ItemTemplate)
                .WithMany()
                .HasForeignKey(item => item.ItemTemplateId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(table =>
            {
                table.HasCheckConstraint(
                    "CK_PlayerItems_Quantity_Range",
                    $"\"Quantity\" BETWEEN 0 AND {ItemTemplate.InventoryMaxQuantity}");
            });
        });
    }
}
