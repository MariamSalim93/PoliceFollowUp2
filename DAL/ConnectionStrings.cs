using System;
using System.Configuration;

namespace DAL
{
    /// <summary>
    /// Connection strings come from a machine environment variable on the server (set once by an admin with
    /// setx /M), so no server name or password is ever in Web.config or git. On a developer PC with no
    /// variable, the local entry in Web.config is used.
    /// </summary>
    public static class ConnectionStrings
    {
        /// <summary>PoliceFollowup database. Server: setx PoliceFollowupContext "..." /M</summary>
        public static string PoliceFollowup => Get("PoliceFollowupContext", "PoliceFollowup");

        /// <summary>SystemPermissions database (users and login). Server: setx SystemPermissionsContext "..." /M</summary>
        public static string SystemPermissions => Get("SystemPermissionsContext", "dbconnectionString");

        private static string Get(string environmentVariable, string webConfigName)
        {
            // Process first, then Machine: the machine value is read from the registry, so it works even
            // when the IIS worker process started before the variable was set.
            string value = Environment.GetEnvironmentVariable(environmentVariable)
                           ?? Environment.GetEnvironmentVariable(environmentVariable, EnvironmentVariableTarget.Machine);
            if (!string.IsNullOrWhiteSpace(value))
                return value;

            value = ConfigurationManager.ConnectionStrings[webConfigName]?.ConnectionString;
            if (!string.IsNullOrWhiteSpace(value))
                return value;

            throw new ConfigurationErrorsException(
                $"No connection string: set the machine environment variable '{environmentVariable}' " +
                $"or the connection string '{webConfigName}' in Web.config.");
        }
    }
}
