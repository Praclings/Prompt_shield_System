using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PromptShield.Web.Models;

namespace PromptShield.Web.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<TargetDocument> Documents => Set<TargetDocument>();
    public DbSet<Chatbot> Chatbots => Set<Chatbot>();
    public DbSet<AttackCategory> AttackCategories => Set<AttackCategory>();
    public DbSet<Attack> Attacks => Set<Attack>();
    public DbSet<TestRun> TestRuns => Set<TestRun>();
    public DbSet<TestRunAttack> TestRunAttacks => Set<TestRunAttack>();
    public DbSet<Trial> Trials => Set<Trial>();
    public DbSet<Finding> Findings => Set<Finding>();
    public DbSet<FindingComment> FindingComments => Set<FindingComment>();
    public DbSet<FindingStatusChange> FindingStatusChanges => Set<FindingStatusChange>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SystemSettings> SystemSettings => Set<SystemSettings>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Chatbot>()
            .HasOne(c => c.Owner).WithMany(u => u.Chatbots)
            .HasForeignKey(c => c.OwnerId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Chatbot>()
            .HasOne(c => c.Document).WithMany(d => d.Chatbots)
            .HasForeignKey(c => c.DocumentId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<TestRun>()
            .HasOne(r => r.Chatbot).WithMany(c => c.TestRuns)
            .HasForeignKey(r => r.ChatbotId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<TestRun>()
            .HasOne(r => r.CreatedBy).WithMany()
            .HasForeignKey(r => r.CreatedById).OnDelete(DeleteBehavior.Restrict);

        // Chatbot deletes cascade to both TestRuns and Findings, so SQL Server
        // rejects a SET NULL path between them as a multiple cascade path.
        // Keep the retest link restricted and clear it explicitly in AdminController.DeleteRun.
        builder.Entity<TestRun>()
            .HasOne(r => r.RetestOfFinding).WithMany()
            .HasForeignKey(r => r.RetestOfFindingId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<TestRunAttack>().HasKey(x => new { x.TestRunId, x.AttackId });
        builder.Entity<TestRunAttack>()
            .HasOne(x => x.TestRun).WithMany(r => r.RunAttacks)
            .HasForeignKey(x => x.TestRunId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TestRunAttack>()
            .HasOne(x => x.Attack).WithMany(a => a.RunAttacks)
            .HasForeignKey(x => x.AttackId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Trial>()
            .HasOne(t => t.TestRun).WithMany(r => r.Trials)
            .HasForeignKey(t => t.TestRunId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Trial>()
            .HasOne(t => t.Attack).WithMany(a => a.Trials)
            .HasForeignKey(t => t.AttackId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Finding>()
            .HasOne(f => f.Chatbot).WithMany(c => c.Findings)
            .HasForeignKey(f => f.ChatbotId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Finding>()
            .HasOne(f => f.Attack).WithMany(a => a.Findings)
            .HasForeignKey(f => f.AttackId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Finding>()
            .HasOne(f => f.FirstRun).WithMany()
            .HasForeignKey(f => f.FirstRunId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Finding>()
            .HasOne(f => f.VerifiedRun).WithMany()
            .HasForeignKey(f => f.VerifiedRunId).OnDelete(DeleteBehavior.Restrict);

        // SQL Server rejects multiple cascade paths from AspNetUsers to Findings.
        // Users are not deleted by the application, so restrict deletion while
        // the finding still references them (preserves the audit trail).
        builder.Entity<Finding>()
            .HasOne(f => f.AssignedTo).WithMany()
            .HasForeignKey(f => f.AssignedToId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Finding>()
            .HasOne(f => f.MitigatedBy).WithMany()
            .HasForeignKey(f => f.MitigatedById).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<FindingComment>()
            .HasOne(c => c.Finding).WithMany(f => f.Comments)
            .HasForeignKey(c => c.FindingId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<FindingComment>()
            .HasOne(c => c.User).WithMany()
            .HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<FindingStatusChange>()
            .HasOne(c => c.Finding).WithMany(f => f.StatusChanges)
            .HasForeignKey(c => c.FindingId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<FindingStatusChange>()
            .HasOne(c => c.ChangedBy).WithMany()
            .HasForeignKey(c => c.ChangedById).OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Notification>()
            .HasOne(n => n.User).WithMany()
            .HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);

        // Singleton settings row always uses Id = 1; SQL Server rejects explicit
        // inserts into an IDENTITY column, so this key is not database-generated.
        builder.Entity<SystemSettings>().Property(s => s.Id).ValueGeneratedNever();

        builder.Entity<Notification>().HasIndex(n => new { n.UserId, n.IsRead });

        builder.Entity<Attack>().HasIndex(a => a.Code).IsUnique();
        builder.Entity<Finding>().HasIndex(f => new { f.ChatbotId, f.AttackId, f.DefenseSetting });
        builder.Entity<TestRun>().HasIndex(r => r.Status);
    }
}
