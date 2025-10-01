using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using YourProject.Data; // Update this namespace
using YourProject.Models; // Update this namespace
using System.Collections.Concurrent;

namespace YourProject.Services
{
    public class HighPerformanceQRScanService
    {
        private readonly ApplicationDbContext _context;
        private readonly IMemoryCache _cache;
        private readonly ILogger<HighPerformanceQRScanService> _logger;
        
        // Concurrent collections for high-performance operations
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _scanSemaphores = new();
        private readonly ConcurrentDictionary<string, QRScanResult> _recentScans = new();
        
        // Cache keys and settings
        private const string INVITATION_CACHE_PREFIX = "invitation_";
        private const int CACHE_DURATION_MINUTES = 30;
        private const int RECENT_SCANS_LIMIT = 1000;

        public HighPerformanceQRScanService(
            ApplicationDbContext context,
            IMemoryCache cache,
            ILogger<HighPerformanceQRScanService> logger)
        {
            _context = context;
            _cache = cache;
            _logger = logger;
        }

        public async Task<QRScanResult> ProcessScanAsync(string qrCode, string guardName, int eventId)
        {
            // Input validation
            if (string.IsNullOrWhiteSpace(qrCode) || string.IsNullOrWhiteSpace(guardName))
            {
                return new QRScanResult 
                { 
                    Success = false, 
                    Result = ScanResultType.Invalid, 
                    Message = "Invalid QR code or guard name" 
                };
            }

            // Get or create semaphore for this QR code to prevent duplicate processing
            var semaphore = _scanSemaphores.GetOrAdd(qrCode, _ => new SemaphoreSlim(1, 1));
            
            try
            {
                // Wait for exclusive access to this QR code (timeout after 5 seconds)
                if (!await semaphore.WaitAsync(TimeSpan.FromSeconds(5)))
                {
                    return new QRScanResult 
                    { 
                        Success = false, 
                        Result = ScanResultType.Processing, 
                        Message = "QR code is being processed by another scanner" 
                    };
                }

                // Check recent scans cache first (in-memory, fastest)
                if (_recentScans.TryGetValue(qrCode, out var recentResult))
                {
                    if (recentResult.ScannedAt > DateTime.UtcNow.AddMinutes(-5)) // Within last 5 minutes
                    {
                        _logger.LogInformation($"QR {qrCode} found in recent scans cache");
                        return recentResult;
                    }
                    else
                    {
                        _recentScans.TryRemove(qrCode, out _); // Remove expired entry
                    }
                }

                // Check memory cache for invitation
                var cacheKey = INVITATION_CACHE_PREFIX + qrCode;
                var invitation = _cache.Get<Invitation>(cacheKey);

                if (invitation == null)
                {
                    // Cache miss - query database with optimized query
                    invitation = await _context.Invitations
                        .AsNoTracking() // Read-only, no change tracking overhead
                        .Include(i => i.Contact)
                        .Include(i => i.Event)
                        .FirstOrDefaultAsync(i => i.QRCode == qrCode);

                    if (invitation != null)
                    {
                        // Cache the invitation for future scans
                        _cache.Set(cacheKey, invitation, TimeSpan.FromMinutes(CACHE_DURATION_MINUTES));
                        _logger.LogInformation($"Cached invitation for QR {qrCode}");
                    }
                }

                // Process the scan result
                var result = await ProcessInvitationScanAsync(invitation, guardName, eventId, qrCode);
                
                // Add to recent scans cache
                if (_recentScans.Count >= RECENT_SCANS_LIMIT)
                {
                    // Remove oldest entries when limit reached
                    var oldestEntries = _recentScans
                        .OrderBy(kvp => kvp.Value.ScannedAt)
                        .Take(100)
                        .Select(kvp => kvp.Key)
                        .ToList();
                    
                    foreach (var oldKey in oldestEntries)
                    {
                        _recentScans.TryRemove(oldKey, out _);
                    }
                }
                
                _recentScans.TryAdd(qrCode, result);
                
                return result;
            }
            finally
            {
                semaphore.Release();
                
                // Clean up semaphore if no longer needed
                _ = Task.Run(async () =>
                {
                    await Task.Delay(TimeSpan.FromMinutes(1));
                    if (semaphore.CurrentCount == 1) // No one waiting
                    {
                        _scanSemaphores.TryRemove(qrCode, out _);
                        semaphore.Dispose();
                    }
                });
            }
        }

        private async Task<QRScanResult> ProcessInvitationScanAsync(Invitation? invitation, string guardName, int eventId, string qrCode)
        {
            var scanTime = DateTime.UtcNow;
            var result = new QRScanResult { ScannedAt = scanTime };

            if (invitation == null)
            {
                result.Success = false;
                result.Result = ScanResultType.NotFound;
                result.Message = "QR code not found";
                
                // Log failed scan attempt without creating database record
                _logger.LogWarning($"Unknown QR code scanned: {qrCode} by guard: {guardName}");
                return result;
            }

            // Validate event ID
            if (invitation.EventId != eventId)
            {
                result.Success = false;
                result.Result = ScanResultType.WrongEvent;
                result.Message = "QR code is for a different event";
                return result;
            }

            // Set guest information
            result.GuestName = invitation.Contact?.Name ?? "Unknown Guest";
            result.Category = invitation.Contact?.Category ?? "";
            result.IsVip = invitation.Contact?.IsVip ?? false;

            // Check expiration
            if (invitation.ExpiresAt < scanTime)
            {
                result.Success = false;
                result.Result = ScanResultType.Expired;
                result.Message = $"Invitation expired on {invitation.ExpiresAt:MMM dd, yyyy}";
                return result;
            }

            // Check if already used
            if (invitation.IsUsed)
            {
                result.Success = false;
                result.Result = ScanResultType.AlreadyUsed;
                result.Message = $"Already used on {invitation.UsedAt:MMM dd, HH:mm} by {invitation.UsedByGuard}";
                result.PreviousUseDate = invitation.UsedAt;
                result.PreviousGuard = invitation.UsedByGuard;
                return result;
            }

            // Valid scan - mark as used
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                // Update invitation
                invitation.IsUsed = true;
                invitation.UsedAt = scanTime;
                invitation.UsedByGuard = guardName;

                // Create scan log
                var scanLog = new QRScan
                {
                    InvitationId = invitation.Id,
                    EventId = eventId,
                    ScannedBy = guardName,
                    ScannedAt = scanTime,
                    Result = ScanResult.Valid,
                    GuestName = result.GuestName,
                    Category = result.Category,
                    IsVip = result.IsVip
                };

                _context.QRScans.Add(scanLog);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                result.Success = true;
                result.Result = ScanResultType.Valid;
                result.Message = $"Welcome {result.GuestName}!";

                // Invalidate cache for this invitation
                var cacheKey = INVITATION_CACHE_PREFIX + qrCode;
                _cache.Remove(cacheKey);

                _logger.LogInformation($"Successful scan: {qrCode} for guest: {result.GuestName} by guard: {guardName}");
                
                return result;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, $"Error processing valid scan for QR: {qrCode}");
                
                result.Success = false;
                result.Result = ScanResultType.DatabaseError;
                result.Message = "Database error occurred";
                return result;
            }
        }

        public async Task<List<QRScanResult>> GetRecentScansAsync(int eventId, int count = 20)
        {
            return await _context.QRScans
                .Where(q => q.EventId == eventId)
                .OrderByDescending(q => q.ScannedAt)
                .Take(count)
                .Select(q => new QRScanResult
                {
                    Success = q.Result == ScanResult.Valid,
                    Result = ConvertScanResult(q.Result),
                    Message = q.Notes ?? "",
                    GuestName = q.GuestName ?? "Unknown",
                    Category = q.Category ?? "",
                    IsVip = q.IsVip,
                    ScannedAt = q.ScannedAt,
                    GuardName = q.ScannedBy ?? "Unknown"
                })
                .ToListAsync();
        }

        public async Task<EventStatistics> GetEventStatisticsAsync(int eventId)
        {
            var stats = await _context.QRScans
                .Where(q => q.EventId == eventId)
                .GroupBy(q => q.Result)
                .Select(g => new { Result = g.Key, Count = g.Count() })
                .ToListAsync();

            var totalInvitations = await _context.Invitations.CountAsync(i => i.EventId == eventId);
            var usedInvitations = await _context.Invitations.CountAsync(i => i.EventId == eventId && i.IsUsed);

            return new EventStatistics
            {
                EventId = eventId,
                TotalInvitations = totalInvitations,
                ScannedCount = usedInvitations,
                ValidScans = stats.FirstOrDefault(s => s.Result == ScanResult.Valid)?.Count ?? 0,
                InvalidScans = stats.Where(s => s.Result != ScanResult.Valid).Sum(s => s.Count),
                LastScanTime = await _context.QRScans
                    .Where(q => q.EventId == eventId)
                    .MaxAsync(q => (DateTime?)q.ScannedAt)
            };
        }

        private static ScanResultType ConvertScanResult(ScanResult scanResult)
        {
            return scanResult switch
            {
                ScanResult.Valid => ScanResultType.Valid,
                ScanResult.AlreadyUsed => ScanResultType.AlreadyUsed,
                ScanResult.Expired => ScanResultType.Expired,
                ScanResult.NotFound => ScanResultType.NotFound,
                _ => ScanResultType.Invalid
            };
        }
    }

    // Supporting classes
    public class QRScanResult
    {
        public bool Success { get; set; }
        public ScanResultType Result { get; set; }
        public string Message { get; set; } = "";
        public string GuestName { get; set; } = "";
        public string Category { get; set; } = "";
        public bool IsVip { get; set; }
        public DateTime ScannedAt { get; set; }
        public string GuardName { get; set; } = "";
        public DateTime? PreviousUseDate { get; set; }
        public string? PreviousGuard { get; set; }
    }

    public enum ScanResultType
    {
        Valid,
        AlreadyUsed,
        Expired,
        NotFound,
        WrongEvent,
        Invalid,
        Processing,
        DatabaseError
    }

    public class EventStatistics
    {
        public int EventId { get; set; }
        public int TotalInvitations { get; set; }
        public int ScannedCount { get; set; }
        public int ValidScans { get; set; }
        public int InvalidScans { get; set; }
        public DateTime? LastScanTime { get; set; }
        public double ScanRate => TotalInvitations > 0 ? (double)ScannedCount / TotalInvitations * 100 : 0;
    }
}