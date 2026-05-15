using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Hubs;

public class SessionHub : Hub
{
    public Task JoinSession(string groupId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, groupId);
}
