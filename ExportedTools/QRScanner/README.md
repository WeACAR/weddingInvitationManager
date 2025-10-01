# QR Scanner Component

A high-performance, lightning-fast QR scanner component for ASP.NET Core applications with real-time capabilities and 60 scans per second performance.

## Features

- **Lightning Fast Scanning**: 60 scans per second with QR-Scanner library
- **Real-time Updates**: SignalR integration for live scan results and statistics
- **High Performance**: Memory caching, concurrent processing, and optimized database queries
- **Duplicate Prevention**: Advanced semaphore-based duplicate scan prevention
- **Public Scanner Access**: Support for both authenticated and public scanner endpoints
- **Live Statistics**: Real-time scanning statistics and recent scans display
- **Responsive UI**: Bootstrap 5-based responsive interface with animations
- **VIP Detection**: Special handling and visual indicators for VIP guests

## Project Structure

```
QRScanner/
├── Controllers/
│   └── QRScannerController.cs      # Main controller with authenticated and public access
├── Views/
│   ├── Scanner.cshtml              # Lightning-fast scanner interface
│   ├── Stats.cshtml               # Real-time statistics dashboard
│   └── Index.cshtml               # Scanner hub/home page
├── Services/
│   ├── QRScanService.cs           # Core QR processing service
│   └── HighPerformanceQRScanService.cs # Advanced caching and performance optimizations
├── Models/
│   ├── QRScan.cs                  # Core scan model and enums
│   └── ViewModels/
│       └── QRScannerViewModel.cs   # View models for scanner and statistics
├── Hubs/
│   └── QRScanHub.cs               # SignalR hub for real-time updates
└── README.md                      # This file
```

## Integration Guide

### 1. Prerequisites

Ensure your project has these NuGet packages:
```xml
<PackageReference Include="Microsoft.AspNetCore.SignalR" Version="1.1.0" />
<PackageReference Include="Microsoft.EntityFrameworkCore" Version="8.0.0" />
<PackageReference Include="Microsoft.Extensions.Caching.Memory" Version="8.0.0" />
```

### 2. Database Models Setup

Add these models to your Entity Framework DbContext:

```csharp
public class ApplicationDbContext : DbContext
{
    public DbSet<QRScan> QRScans { get; set; }
    // Your existing models: Invitation, Event, Contact, etc.
}
```

**Required Models in Your Project:**
- `Invitation` - with properties: Id, QRCode, EventId, ExpiresAt, IsUsed, UsedAt, UsedByGuard, Contact
- `Event` - with properties: Id, Name, Date, Location
- `Contact` - with properties: Id, Name, Category, IsVip

### 3. Namespace Updates

Update all namespace references from `YourProject` to your actual project namespace:

**Controllers:**
```csharp
using YourActualProject.Services;
using YourActualProject.Models;
using YourActualProject.Models.ViewModels;
using YourActualProject.Hubs;
```

**Services:**
```csharp
using YourActualProject.Data;
using YourActualProject.Models;
```

**Models:**
```csharp
namespace YourActualProject.Models
namespace YourActualProject.Models.ViewModels
```

**Hubs:**
```csharp
namespace YourActualProject.Hubs
```

### 4. Startup Configuration

Add these services to your `Program.cs`:

```csharp
// Services
builder.Services.AddScoped<QRScanService>();
builder.Services.AddScoped<HighPerformanceQRScanService>();
builder.Services.AddMemoryCache();
builder.Services.AddSignalR();

// After app.Build()
app.MapHub<QRScanHub>("/qrscanhub");
```

### 5. Frontend Dependencies

Add these JavaScript libraries to your layout or scanner pages:

```html
<!-- QR Scanner Library -->
<script src="https://unpkg.com/qr-scanner@1.4.2/qr-scanner.umd.min.js"></script>

<!-- SignalR -->
<script src="~/lib/microsoft/signalr/signalr.min.js"></script>

<!-- Bootstrap 5 (if not already included) -->
<link href="https://cdn.jsdelivr.net/npm/bootstrap@5.1.3/dist/css/bootstrap.min.css" rel="stylesheet">
<script src="https://cdn.jsdelivr.net/npm/bootstrap@5.1.3/dist/js/bootstrap.bundle.min.js"></script>
```

### 6. Routing Setup

Add routes to your controller registration or use the existing MVC routing:

```csharp
app.MapControllerRoute(
    name: "qrscanner",
    pattern: "QRScanner/{action=Index}/{id?}",
    defaults: new { controller = "QRScanner" });
```

### 7. Public Scanner Access (Optional)

The component includes public scanner endpoints that don't require authentication:
- `/QRScanner/PublicScanner/{eventId}` - Public scanner interface
- `/QRScanner/ProcessScanPublic` - Public scan processing endpoint

To enable public access, ensure your authentication configuration allows these endpoints:

```csharp
app.MapControllerRoute(
    name: "public-scanner",
    pattern: "scan/{eventId:int}",
    defaults: new { controller = "QRScanner", action = "PublicScanner" });
```

## Usage

### Basic Scanner
Navigate to `/QRScanner` for the authenticated scanner interface.

### Public Scanner
Navigate to `/QRScanner/PublicScanner/{eventId}` for public access scanning.

### Statistics Dashboard
Navigate to `/QRScanner/Stats/{eventId}` for real-time statistics.

## Performance Features

### High-Performance Service
The `HighPerformanceQRScanService` provides:
- **Memory Caching**: 30-minute invitation caching
- **Recent Scans Cache**: In-memory cache of last 1000 scans
- **Concurrent Processing**: Semaphore-based duplicate prevention
- **Optimized Queries**: AsNoTracking() for read-only operations
- **Transaction Management**: Atomic updates with rollback support

### Lightning-Fast Scanning
- 60 scans per second capability
- Sub-second response times
- Real-time visual feedback
- Automatic duplicate prevention

## Customization

### Styling
The scanner uses Bootstrap 5 classes. Customize the appearance by modifying the CSS classes in the views.

### Scan Processing
Modify the scan processing logic in `QRScanService.cs` or `HighPerformanceQRScanService.cs` to match your business requirements.

### Real-time Updates
Customize SignalR notifications in `QRScanHub.cs` and the corresponding JavaScript in the views.

## API Endpoints

### Authenticated Endpoints
- `GET /QRScanner` - Scanner home page
- `GET /QRScanner/Scanner/{eventId}` - Authenticated scanner interface  
- `POST /QRScanner/ProcessScan` - Process QR scan (authenticated)
- `GET /QRScanner/Stats/{eventId}` - Statistics dashboard

### Public Endpoints
- `GET /QRScanner/PublicScanner/{eventId}` - Public scanner interface
- `POST /QRScanner/ProcessScanPublic` - Process QR scan (public)

### API Response Format
```json
{
  "result": "Valid|AlreadyUsed|Expired|NotFound|Invalid",
  "message": "Welcome John Doe!",
  "guestName": "John Doe",
  "category": "Family",
  "isVip": false,
  "scannedAt": "2024-01-01T12:00:00Z",
  "guardName": "Security Guard 1"
}
```

## Security Considerations

- Authenticated scanner requires user login
- Public scanner can be restricted by IP or other middleware
- SignalR connections are authorized by default
- QR codes should be cryptographically secure
- Rate limiting can be applied to prevent abuse

## Browser Compatibility

- Chrome 87+ (recommended for best camera performance)
- Firefox 78+
- Safari 14+
- Edge 87+

Mobile browsers are fully supported with responsive design.

## Troubleshooting

### Camera Access Issues
- Ensure HTTPS is used for camera access
- Check browser permissions for camera access
- Verify camera is not in use by another application

### Performance Issues
- Enable the `HighPerformanceQRScanService` for better caching
- Ensure proper database indexing on QRCode fields
- Monitor memory usage with large scan volumes

### SignalR Connection Issues
- Verify SignalR hub is properly mapped in startup
- Check browser console for connection errors
- Ensure proper authentication for hub access

## License

This component is provided as-is for integration into your projects. Modify as needed for your specific requirements.