using Microsoft.EntityFrameworkCore;

namespace Override.Api.Data;

public sealed class OverrideDbContext(DbContextOptions<OverrideDbContext> options) : DbContext(options)
{
    public const string SchemaName = "override";

    // Identity & Sessions
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();

    // Knowledge Library
    public DbSet<CatalogNode> CatalogNodes => Set<CatalogNode>();
    public DbSet<CatalogPrerequisite> CatalogPrerequisites => Set<CatalogPrerequisite>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LessonAsset> LessonAssets => Set<LessonAsset>();

    // Learning Roadmaps
    public DbSet<Roadmap> Roadmaps => Set<Roadmap>();
    public DbSet<RoadmapTopic> RoadmapTopics => Set<RoadmapTopic>();
    public DbSet<UserRoadmap> UserRoadmaps => Set<UserRoadmap>();

    // Learning Progress
    public DbSet<UserTopicProgress> UserTopicProgress => Set<UserTopicProgress>();
    public DbSet<UserSectionProgress> UserSectionProgress => Set<UserSectionProgress>();
    public DbSet<AssessmentAttempt> AssessmentAttempts => Set<AssessmentAttempt>();
    public DbSet<RevisionSchedule> RevisionSchedules => Set<RevisionSchedule>();

    // Personal Learning
    public DbSet<Bookmark> Bookmarks => Set<Bookmark>();
    public DbSet<PersonalNote> PersonalNotes => Set<PersonalNote>();
    public DbSet<TopicSuggestion> TopicSuggestions => Set<TopicSuggestion>();

    // Gamification
    public DbSet<UserActivity> UserActivity => Set<UserActivity>();
    public DbSet<UserXpTransaction> UserXpTransactions => Set<UserXpTransaction>();

    // Administration
    public DbSet<ImportHistory> ImportHistory => Set<ImportHistory>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();

    // Search Index
    public DbSet<LessonSearchEntry> LessonSearchEntries => Set<LessonSearchEntry>();

    // Learning Engagement Tracking
    public DbSet<LearningEngagementDaily> LearningEngagementDaily => Set<LearningEngagementDaily>();
    public DbSet<LearningHeartbeatState> LearningHeartbeatStates => Set<LearningHeartbeatState>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ApplyTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ApplyTimestamps()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<IHasTimestamps>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAtUtc == default)
                {
                    entry.Entity.CreatedAtUtc = now;
                }

                entry.Entity.UpdatedAtUtc = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = now;
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema(SchemaName);

        // Identity & Sessions
        modelBuilder.Entity<UserProfile>(entity =>
        {
            entity.ToTable("user_profiles");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Role).HasDefaultValue(AppRoles.Learner).IsRequired();
            entity.Property(x => x.AccessIdHash).IsRequired();
            entity.Property(x => x.IsActive).HasDefaultValue(true).IsRequired();
            entity.HasIndex(x => x.Role);
            entity.HasIndex(x => x.IsActive);
            entity.HasIndex(x => x.AccessIdHash).IsUnique();
        });

        modelBuilder.Entity<UserSession>(entity =>
        {
            entity.ToTable("user_sessions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TokenHash).IsRequired();

            entity.HasOne(x => x.User)
                .WithMany(x => x.Sessions)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.ExpiresAtUtc });
        });

        // Knowledge Library
        modelBuilder.Entity<CatalogNode>(entity =>
        {
            entity.ToTable("catalog_nodes");
            entity.HasKey(x => x.Id);
            entity.HasOne(x => x.Parent)
                .WithMany(x => x.Children)
                .HasForeignKey(x => x.ParentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(x => x.TagsJson).HasColumnType("jsonb");
            entity.Property(x => x.IsActiveLibrary).HasDefaultValue(false).IsRequired();
            entity.Property(x => x.IsArchived).HasDefaultValue(false).IsRequired();
            entity.Property(x => x.IsLegacy).HasDefaultValue(false).IsRequired();
            entity.Property(x => x.DisplayOrder).HasDefaultValue(0).IsRequired();

            entity.HasIndex(x => x.ParentId);
            entity.HasIndex(x => x.NodeType);
            entity.HasIndex(x => x.Sequence);
            entity.HasIndex(x => new { x.NodeType, x.IsLearnable });
            entity.HasIndex(x => new { x.NodeType, x.IsActiveLibrary, x.IsArchived });
            entity.HasIndex(x => x.CategoryId);
            entity.HasIndex(x => x.DisplayOrder);
            entity.HasIndex(x => x.Name);
        });

        modelBuilder.Entity<CatalogPrerequisite>(entity =>
        {
            entity.ToTable("catalog_prerequisites");
            entity.HasKey(x => new { x.NodeId, x.PrerequisiteNodeId });

            entity.HasOne(x => x.Node)
                .WithMany(x => x.Prerequisites)
                .HasForeignKey(x => x.NodeId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.PrerequisiteNode)
                .WithMany(x => x.DependentNodes)
                .HasForeignKey(x => x.PrerequisiteNodeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Lesson>(entity =>
        {
            entity.ToTable("lessons");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.DocumentJson).HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.Status).HasDefaultValue(LessonStatuses.Draft).IsRequired();

            entity.HasOne(x => x.Topic)
                .WithMany(x => x.Lessons)
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PublishedByUser)
                .WithMany()
                .HasForeignKey(x => x.PublishedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(x => new { x.TopicId, x.Revision }).IsUnique();
            entity.HasIndex(x => x.TopicId)
                .IsUnique()
                .HasFilter("\"Status\" = 'Published' AND \"IsActivePublished\" = TRUE")
                .HasDatabaseName("ix_lessons_single_active_published");
            entity.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<LessonAsset>(entity =>
        {
            entity.ToTable("lesson_assets");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.Lesson)
                .WithMany(x => x.Assets)
                .HasForeignKey(x => x.LessonId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(x => x.AssetKey).IsUnique();
        });

        // Learning Roadmaps
        modelBuilder.Entity<Roadmap>(entity =>
        {
            entity.ToTable("roadmaps");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Slug).IsUnique();
        });

        modelBuilder.Entity<RoadmapTopic>(entity =>
        {
            entity.ToTable("roadmap_topics");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.Roadmap)
                .WithMany(x => x.Topics)
                .HasForeignKey(x => x.RoadmapId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.RoadmapId, x.TopicId }).IsUnique();
            entity.HasIndex(x => new { x.RoadmapId, x.SortOrder });
        });

        modelBuilder.Entity<UserRoadmap>(entity =>
        {
            entity.ToTable("user_roadmaps");
            entity.HasKey(x => new { x.UserId, x.RoadmapId });

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Roadmap)
                .WithMany(x => x.Enrollments)
                .HasForeignKey(x => x.RoadmapId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Learning Progress
        modelBuilder.Entity<UserTopicProgress>(entity =>
        {
            entity.ToTable("user_topic_progress");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.UserId, x.TopicId, x.DifficultyLevel }).IsUnique();
        });

        modelBuilder.Entity<UserSectionProgress>(entity =>
        {
            entity.ToTable("user_section_progress");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.UserId, x.TopicId, x.DifficultyLevel, x.LessonRevision, x.SectionId })
                .IsUnique();
        });

        modelBuilder.Entity<AssessmentAttempt>(entity =>
        {
            entity.ToTable("assessment_attempts");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.AnswersJson).HasColumnType("jsonb").IsRequired();

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Lesson)
                .WithMany()
                .HasForeignKey(x => x.LessonId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.UserId, x.TopicId, x.SubmittedAtUtc });
        });

        modelBuilder.Entity<RevisionSchedule>(entity =>
        {
            entity.ToTable("revision_schedules");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.UserId, x.TopicId, x.DifficultyLevel }).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.DueAtUtc });
        });

        // Personal Learning
        modelBuilder.Entity<Bookmark>(entity =>
        {
            entity.ToTable("bookmarks");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.BookmarkType).HasDefaultValue(BookmarkTypes.Topic).IsRequired();
            entity.Property(x => x.TargetKey).HasDefaultValue("topic").IsRequired();

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.UserId, x.TopicId, x.TargetKey }).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
        });

        modelBuilder.Entity<PersonalNote>(entity =>
        {
            entity.ToTable("personal_notes");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.UserId, x.TopicId, x.SectionId });
        });

        modelBuilder.Entity<TopicSuggestion>(entity =>
        {
            entity.ToTable("topic_suggestions");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Status).HasDefaultValue(SuggestionStatuses.Pending).IsRequired();

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.ReviewedByUser)
                .WithMany()
                .HasForeignKey(x => x.ReviewedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(x => x.Status);
            entity.HasIndex(x => x.UserId);
        });

        // Gamification
        modelBuilder.Entity<UserActivity>(entity =>
        {
            entity.ToTable("user_activity");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => new { x.UserId, x.ActivityDate });
        });

        modelBuilder.Entity<UserXpTransaction>(entity =>
        {
            entity.ToTable("user_xp_transactions");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
        });

        // Administration
        modelBuilder.Entity<ImportHistory>(entity =>
        {
            entity.ToTable("import_history");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ErrorDetailsJson).HasColumnType("jsonb");

            entity.HasOne(x => x.ImportedByUser)
                .WithMany()
                .HasForeignKey(x => x.ImportedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(x => new { x.ImportType, x.StartedAtUtc });
        });

        modelBuilder.Entity<LessonSearchEntry>(entity =>
        {
            entity.ToTable("lesson_search_entries");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.EntryType).HasDefaultValue(SearchEntryTypes.Section).IsRequired();
            entity.Property(x => x.TopicTitle).IsRequired();
            entity.Property(x => x.BodyText).IsRequired();

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Lesson)
                .WithMany()
                .HasForeignKey(x => x.LessonId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.TopicId);
            entity.HasIndex(x => x.LessonId);
            entity.HasIndex(x => new { x.TopicId, x.DifficultyLevel, x.SectionId });
        });

        modelBuilder.Entity<AdminAuditLog>(entity =>
        {
            entity.ToTable("admin_audit_logs");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.MetadataJson).HasColumnType("jsonb");
            entity.Property(x => x.Result).HasDefaultValue("Succeeded").IsRequired();

            entity.HasOne(x => x.AdminUser)
                .WithMany()
                .HasForeignKey(x => x.AdminUserId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(x => x.CreatedAtUtc);
            entity.HasIndex(x => new { x.TargetType, x.TargetId });
            entity.HasIndex(x => x.AdminUserId);
        });

        modelBuilder.Entity<LearningEngagementDaily>(entity =>
        {
            entity.ToTable("learning_engagement_daily");
            entity.HasKey(x => x.Id);

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Topic)
                .WithMany()
                .HasForeignKey(x => x.TopicId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new { x.UserId, x.EngagementDate, x.TopicId, x.DifficultyLevel, x.LessonRevision, x.SectionId })
                .IsUnique()
                .HasDatabaseName("ix_learning_engagement_daily_unique");
            entity.HasIndex(x => x.EngagementDate);
            entity.HasIndex(x => new { x.TopicId, x.EngagementDate });
            entity.HasIndex(x => new { x.UserId, x.EngagementDate });
        });

        modelBuilder.Entity<LearningHeartbeatState>(entity =>
        {
            entity.ToTable("learning_heartbeat_states");
            entity.HasKey(x => x.UserId);

            entity.HasOne(x => x.User)
                .WithOne()
                .HasForeignKey<LearningHeartbeatState>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
