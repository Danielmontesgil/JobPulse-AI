using Microsoft.EntityFrameworkCore;
using JobPulse.Api.Models;

namespace JobPulse.Api.Data;

public class JobPulseDbContext : DbContext 
{
    public DbSet<JobPosting> JobPostings => Set<JobPosting>();
    
    public JobPulseDbContext(DbContextOptions<JobPulseDbContext> options) : base(options) { }
    
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<JobPosting>()
            .HasIndex(j => new { j.Source, j.ExternalId })
            .IsUnique();
    }
}