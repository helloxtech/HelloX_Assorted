using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace HelloX.Plugins.Invoice
{
    /// <summary>
    /// Plugin to update child hx_timeentry records based on the statuscode of the hx_invoice record.
    /// Triggered on Create and Update events of the hx_invoice table.
    /// </summary>
    public class SetTimeEntriesStatus : IPlugin
    {
        /// <summary>
        /// Executes the plugin logic to update related hx_timeentry records.
        /// </summary>
        /// <param name="serviceProvider">Service provider from the CRM platform.</param>
        public void Execute(IServiceProvider serviceProvider)
        {
            // Obtain the tracing service for logging purposes.
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            // Obtain the execution context which contains information about the plugin execution.
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            // Obtain the organization service to perform data operations.
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            try
            {
                // Process only Create or Update messages.
                if (context.MessageName != "Create" && context.MessageName != "Update")
                {
                    return;
                }

                // Ensure the plugin is registered on the hx_invoice entity.
                if (!context.PrimaryEntityName.Equals("hx_invoice", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                tracingService.Trace("Entered SetTimeEntriesStatus Plugin");

                // Check if the InputParameters contain a Target entity.
                if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity))
                {
                    return;
                }

                // Cast the Target object to an Entity.
                Entity target = (Entity)context.InputParameters["Target"];

                // Check if the statuscode attribute exists and is not null.
                if (!target.Attributes.Contains("statuscode") || target["statuscode"] == null)
                {
                    return;
                }

                // Retrieve the statuscode value from the Target entity.
                int statuscode = ((OptionSetValue)target["statuscode"]).Value;
                Guid invoiceId = target.Id;

                // Build a query to retrieve all hx_timeentry child records where hx_invoiceid equals the current invoice id.
                QueryExpression query = new QueryExpression("hx_timeentry")
                {
                    ColumnSet = new ColumnSet("statecode", "statuscode"),
                    Criteria = new FilterExpression()
                    {
                        Conditions =
                        {
                            new ConditionExpression("hx_invoiceid", ConditionOperator.Equal, invoiceId)
                        }
                    }
                };

                // Retrieve the child hx_timeentry records.
                EntityCollection timeEntries = service.RetrieveMultiple(query);

                // Loop through each child record.
                foreach (Entity timeEntry in timeEntries.Entities)
                {
                    // Create an entity instance for updating the record.
                    Entity updateEntry = new Entity(timeEntry.LogicalName)
                    {
                        Id = timeEntry.Id
                    };

                    // If the invoice statuscode equals Paid (2),
                    // set the child record's statecode to Inactive (1) and statuscode to Paid (2).
                    if (statuscode == 2)
                    {
                        updateEntry["statecode"] = new OptionSetValue(1);   // Inactive
                        updateEntry["statuscode"] = new OptionSetValue(2);    // Paid
                    }
                    // If the invoice statuscode equals Submitted (123200001),
                    // set the child record's statecode to Active (0) and statuscode to Submitted (123200001).
                    else if (statuscode == 123200001)
                    {
                        updateEntry["statecode"] = new OptionSetValue(0);           // Active
                        updateEntry["statuscode"] = new OptionSetValue(123200001);    // Submitted
                    }
                    else
                    {
                        // If statuscode does not match any defined conditions, skip updating.
                        continue;
                    }

                    // Update the hx_timeentry record.
                    service.Update(updateEntry);

                    // Log the update action with the record Id.
                    tracingService.Trace("Updated hx_timeentry record with Id: " + timeEntry.Id.ToString());
                }
            }
            catch (Exception ex)
            {
                // Log the exception details.
                tracingService.Trace("Exception: " + ex.ToString());

                // Propagate the exception to the platform.
                throw new InvalidPluginExecutionException("An error occurred in SetTimeEntriesStatus plugin.", ex);
            }
        }
    }
}
