using Microsoft.EntityFrameworkCore;
using JobPulse.Api.Models;

namespace JobPulse.Api.Data;

public class JobPulseDbContext : DbContext 
{
    public DbSet<JobPosting> JobPostings => Set<JobPosting>();
    public DbSet<CandidateProfile> CandidateProfiles => Set<CandidateProfile>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    
    public JobPulseDbContext(DbContextOptions<JobPulseDbContext> options) : base(options) { }
    
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CandidateProfile>()
            .Property(p => p.Id)
            .ValueGeneratedNever();

        modelBuilder.Entity<JobPosting>()
            .HasIndex(j => new { j.Source, j.ExternalId })
            .IsUnique();
        
        modelBuilder.Entity<JobPosting>()
            .HasIndex(j => j.ClassifiedAt)
            .HasFilter("\"ClassifiedAt\" IS NULL");
        
        modelBuilder.Entity<JobPosting>()
            .HasIndex(j => j.NotifiedAt)
            .HasFilter("\"NotifiedAt\" IS NULL");
        
        modelBuilder.Entity<JobPosting>()
            .HasIndex(j => new { j.MatchScore, j.PublishedAt });

        modelBuilder.Entity<JobApplication>(entity =>
        {
            entity.HasIndex(a => a.JobPostingId)
                .IsUnique();

            entity.HasIndex(a => a.Status);

            entity.Property(a => a.Status)
                .HasConversion<string>()
                .HasMaxLength(32);

            entity.HasOne(a => a.JobPosting)
                .WithOne()
                .HasForeignKey<JobApplication>(a => a.JobPostingId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}