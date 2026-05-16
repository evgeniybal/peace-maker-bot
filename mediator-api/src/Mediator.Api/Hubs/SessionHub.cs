using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace Mediator.Api.Hubs;

public class SessionHub : Hub
{
    private static readonly ConcurrentDictionary<string, string> _connectionJointRoom = new();

    public Task JoinSession(string groupId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, groupId);

    public async Task JoinJointRoom(string sessionGroupId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, sessionGroupId);
        _connectionJointRoom[Context.ConnectionId] = sessionGroupId;
        await Clients.OthersInGroup(sessionGroupId).SendAsync("ParticipantReconnected");
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (_connectionJointRoom.TryRemove(Context.ConnectionId, out var sessionGroupId))
        {
            await Clients.Group(sessionGroupId).SendAsync("ParticipantDisconnected");
        }
        await base.OnDisconnectedAsync(exception);
    }
}
