using System;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace HelloX.Plugins.PDFSetting
{
    /**
     * Plugin to update pdfsettingsjson based on tableNames input.
     *
     * Usage: Triggered by unbound action EnableExportToPDF with input parameter "tableNames"
     * (e.g. "quote, contact,   account,invoice"). Retrieves the first pdfsetting record and updates it.
     */
    public class EnablePdfSetting : IPlugin
    {
        /**
         * Executes the plugin.
         *
         * @param serviceProvider IServiceProvider instance.
         */
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            tracingService.Trace("Plugin execution started.");

            // Check if action name is EnableExportToPDF
            if (!string.Equals(context.MessageName, "hx_EnableExportToPDF", StringComparison.OrdinalIgnoreCase))
            {
                tracingService.Trace($"Action {context.MessageName} is not hx_EnableExportToPDF. Exiting plugin.");
                return;
            }

            // Validate input parameter "tableNames"
            if (!context.InputParameters.Contains("tableNames") || context.InputParameters["tableNames"] == null)
            {
                tracingService.Trace("Missing tableNames parameter.");
                throw new InvalidPluginExecutionException("Missing tableNames parameter.");
            }

            string tableNamesString = context.InputParameters["tableNames"] as string;
            if (string.IsNullOrWhiteSpace(tableNamesString))
            {
                tracingService.Trace("tableNames parameter is empty.");
                throw new InvalidPluginExecutionException("tableNames parameter is empty.");
            }

            tracingService.Trace($"Received tableNames: {tableNamesString}");

            // Parse table names and build JSON string
            string[] tableNames = tableNamesString.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var trimmedTables = tableNames.Select(t => t.Trim()).Where(t => !string.IsNullOrEmpty(t));
            string json = "{" + string.Join(",", trimmedTables.Select(t => "\"" + t + "\":true")) + "}";
            tracingService.Trace($"Constructed JSON: {json}");

            // Retrieve first pdfsetting record
            QueryExpression query = new QueryExpression("pdfsetting")
            {
                ColumnSet = new ColumnSet("pdfsettingsjson"),
                TopCount = 1
            };
            EntityCollection results = service.RetrieveMultiple(query);
            if (results.Entities == null || results.Entities.Count == 0)
            {
                tracingService.Trace("No pdfsetting record found.");
                throw new InvalidPluginExecutionException("No pdfsetting record found.");
            }

            Entity pdfSetting = results.Entities.First();
            tracingService.Trace($"Retrieved pdfsetting record with ID: {pdfSetting.Id}");

            pdfSetting["pdfsettingsjson"] = json;
            service.Update(pdfSetting);
            tracingService.Trace("Updated pdfsettingsjson field successfully.");
            tracingService.Trace("Plugin execution completed.");
        }
    }
}
