namespace PlayVia.Application.Dtos.Servers;

// Safe explanations of ServerLifecyclePolicy rejection codes.
public static class ServerLifecycleMessages
{
    public static string Rejection(string code) => code switch
    {
        "server_deleted" => "The server was deleted.",
        "server_deleting" => "The server is being deleted.",
        "operation_in_progress" => "Another operation is already in progress for this server. Wait for it to finish.",
        "server_not_provisioned" => "The server has no runtime resources to start or stop. Delete it and create it again.",
        "server_already_running" => "The server is already running.",
        "server_not_running" => "The server is not running. Start it instead.",
        "configuration_changed" => "The configuration was changed by another request. Reload it and try again.",
        "server_already_stopped" => "The server is already stopped.",
        "server_already_created" => "The server was already created.",
        "server_changed" => "The server changed while the request was processed. Refresh and try again.",
        "idempotency_key_conflict" => "This request key was already used for a different operation.",
        "maintenance_active" => "The server is already in maintenance mode.",
        "maintenance_not_active" => "The server is not in maintenance mode.",
        "server_not_stopped" => "Stop the server before starting maintenance mode: maintenance runs the container without the game.",
        _ => "This operation is not supported."
    };

    public static string Accepted(Domain.Enums.ServerOperationType type) => type switch
    {
        Domain.Enums.ServerOperationType.Create =>
            "Server creation has started. Follow its progress on My Servers.",
        Domain.Enums.ServerOperationType.Start => "The server is starting.",
        Domain.Enums.ServerOperationType.Stop => "The server is stopping.",
        Domain.Enums.ServerOperationType.Delete => "The server is being deleted.",
        Domain.Enums.ServerOperationType.Restart => "The server is restarting.",
        Domain.Enums.ServerOperationType.UpdateConfiguration => "The configuration change was accepted.",
        Domain.Enums.ServerOperationType.ManageMods => "The mod change was accepted.",
        Domain.Enums.ServerOperationType.ManageWorlds => "The world change was accepted.",
        Domain.Enums.ServerOperationType.UpdateMotd => "The MOTD change was accepted.",
        Domain.Enums.ServerOperationType.StartMaintenance => "Maintenance mode is starting.",
        Domain.Enums.ServerOperationType.StopMaintenance => "Maintenance mode is ending.",
        _ => "The operation was accepted."
    };
}
