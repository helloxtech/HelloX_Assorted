using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace HelloX.Plugins.TimeEntry
{
    /**
     * Updates child hx_timeentrytask records to match the parent hx_timeentry hx_date.
     * @returns void
     * @usage Register on Update of hx_date attribute of hx_timeentry entity (PreOperation).
     */
    public class UpdateTimeEntryTasksDates : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            tracingService.Trace("Begin UpdateTimeEntryTasksDates execution.");

            if (context.MessageName != "Update"
                || context.PrimaryEntityName != "hx_timeentry"
                || !context.InputParameters.Contains("Target")
                || !(context.InputParameters["Target"] is Entity targetEntity))
            {
                tracingService.Trace("Trigger conditions not met. Exiting.");
                return;
            }

            if (!targetEntity.Contains("hx_date"))
            {
                tracingService.Trace("hx_date not updated. Exiting.");
                return;
            }

            DateTime newDate = targetEntity.GetAttributeValue<DateTime>("hx_date");
            tracingService.Trace($"New hx_date = {newDate}.");

            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            QueryExpression query = new QueryExpression("hx_timeentrytask")
            {
                ColumnSet = new ColumnSet("hx_timeentrytaskid"),
                Criteria = new FilterExpression
                {
                    Conditions =
                    {
                        new ConditionExpression("hx_timeentryid", ConditionOperator.Equal, targetEntity.Id)
                    }
                }
            };

            var tasks = service.RetrieveMultiple(query).Entities;
            tracingService.Trace($"Retrieved {tasks.Count} tasks.");

            foreach (Entity task in tasks)
            {
                Entity taskToUpdate = new Entity("hx_timeentrytask", task.Id)
                {
                    ["hx_date"] = newDate
                };
                service.Update(taskToUpdate);
                tracingService.Trace($"Updated task {task.Id} hx_date to {newDate}.");
            }

            tracingService.Trace("Completed UpdateTimeEntryTasksDates execution.");
        }
    }
}
