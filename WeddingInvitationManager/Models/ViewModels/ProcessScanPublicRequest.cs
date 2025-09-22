namespace WeddingInvitationManager.Models.ViewModels
{
    public class ProcessScanPublicRequest
    {
        public string QRCode { get; set; } = string.Empty;
        public string GuardName { get; set; } = string.Empty;
        public int EventId { get; set; }
        public string UserId { get; set; } = string.Empty;
    }
}
