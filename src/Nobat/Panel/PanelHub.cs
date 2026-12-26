using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Nobat.Data;

namespace Nobat.Panel;

public static class User
{
    public static int StaffId(this ClaimsPrincipal user) => int.Parse(user.FindFirstValue("staff")!);
    public static int BusinessId(this ClaimsPrincipal user) => int.Parse(user.FindFirstValue("business")!);
    public static bool IsOwner(this ClaimsPrincipal user) => user.IsInRole(nameof(Role.Owner));
}

// Only says "something changed". The page then asks the API, which checks what this person may see.
[Authorize]
public class PanelHub : Hub
{
    public override Task OnConnectedAsync() =>
        Groups.AddToGroupAsync(Context.ConnectionId, Context.User!.IsOwner() ? $"business-{Context.User!.BusinessId()}" : $"staff-{Context.User!.StaffId()}");

    public static Task TellAsync(IHubContext<PanelHub> hub, Appointment appointment) =>
        hub.Clients.Groups($"business-{appointment.BusinessId}", $"staff-{appointment.StaffId}").SendAsync("changed");
}
