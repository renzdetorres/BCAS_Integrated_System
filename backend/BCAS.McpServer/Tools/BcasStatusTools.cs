
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace BCAS.McpServer.Tools;

[McpServerToolType]
public class BcasStatusTools
{
    [McpServerTool, Description("Returns a basic status message for the BCAS MCP server.")]
    public static string GetBcasServerStatus()
    {
        return "BCAS MCP server is running. Database access has not been enabled yet.";
    }
}
