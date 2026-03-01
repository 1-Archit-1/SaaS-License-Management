using Microsoft.EntityFrameworkCore;
using Backend.Data;

namespace Backend.Jobs;
public class LicenseRenewalService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<LicenseRenewalService> _logger;

    public LicenseRenewalService(IServiceProvider serviceProvider, ILogger<LicenseRenewalService> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("License Auto-Renewal background job started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessRenewalsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                // Catch errors inside the loop
                _logger.LogError(ex, "An error occurred while renewing licenses.");
            }

            // Wait  30 seconds
            await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
        }
    }

    private async Task ProcessRenewalsAsync(CancellationToken stoppingToken)
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var threshold = DateTime.UtcNow.AddSeconds(50);

        // Find all licenses that are active and have AutoRenewal on
        var licensesToRenew = await dbContext.Licenses
            .Where(l => l.IsActive 
                     && l.AutoRenewal 
                     && l.ExpirationDate <= threshold)
            .ToListAsync(stoppingToken);

        if (!licensesToRenew.Any())
        {
            return;
        }

        foreach (var license in licensesToRenew)
        {
            license.ExpirationDate = DateTime.UtcNow.AddMinutes(10);
            license.UpdatedAt = DateTime.UtcNow;
            _logger.LogInformation("Auto-renewed License {LicenseId}. New expiration: {Date}", license.Id, license.ExpirationDate);
        }

        // 5. Save changes to the database
        await dbContext.SaveChangesAsync(stoppingToken);
    }
}