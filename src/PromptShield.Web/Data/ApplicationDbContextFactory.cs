using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PromptShield.Web.Data;

/// <summary>
/// Used only by the EF Core CLI so migrations can be generated without
/// starting the web host (which would create and seed the database).
/// </summary>
public class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite("Data Source=promptshield.db")
            .Options;
        return new ApplicationDbContext(options);
    }
}
