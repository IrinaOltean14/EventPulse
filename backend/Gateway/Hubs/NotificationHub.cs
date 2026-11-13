using Microsoft.AspNetCore.SignalR;
using System.Text.RegularExpressions;

namespace Gateway.Hubs
{
    public class NotificationHub : Hub
    {
        // Clients automatically join a group based on their email when connected
        public override async Task OnConnectedAsync()
        {
            var email = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
            if (!string.IsNullOrEmpty(email))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, email);
            }

            await base.OnConnectedAsync();
        }
    }
}
