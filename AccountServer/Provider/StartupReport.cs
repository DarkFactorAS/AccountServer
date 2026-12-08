using System;
using System.Collections.Generic;
using DFCommonLib.DataAccess;
using DFCommonLib.Logger;
using DFCommonLib.Utils;

namespace AccountServer.Provider
{
    /// <summary>
    /// Prints the registered OAuth2 client ids at startup. Never reads or logs secrets.
    /// </summary>
    public static class StartupReport
    {
        private const string Section = "Startup";

        public static void LogOAuth2Clients()
        {
            try
            {
                var connection = DFServices.GetService<IDbConnectionFactory>();
                var ids = new List<string>();
                using (var cmd = connection.CreateCommand("SELECT client_id FROM oauth2_clients ORDER BY id"))
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        ids.Add(reader["client_id"].ToString());
                    }
                }

                if (ids.Count == 0)
                {
                    DFLogger.LogOutput(DFLogLevel.WARNING, Section, "OAuth2 clients (0): none registered");
                }
                else
                {
                    DFLogger.LogOutput(DFLogLevel.INFO, Section,
                        string.Format("OAuth2 clients ({0}): {1}", ids.Count, string.Join(", ", ids)));
                }
            }
            catch (Exception ex)
            {
                DFLogger.LogOutput(DFLogLevel.WARNING, Section, "Could not list OAuth2 clients: " + ex.Message);
            }
        }
    }
}
