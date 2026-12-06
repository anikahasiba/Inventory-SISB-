namespace SISB.Web.UI.Models
{
    public class ErrorViewModel
    {
        public string? RequestId { get; set; }

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);

        public string Title { get; set; } = "Something went wrong";

        public string Message { get; set; } =
            "An unexpected error occurred while processing your request.";

        public string ErrorCode { get; set; } = "GENERAL_ERROR";

        public string ReturnUrl { get; set; } = "/";
    }
}
