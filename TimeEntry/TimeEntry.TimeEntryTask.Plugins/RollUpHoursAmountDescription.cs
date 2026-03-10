using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace TimeEntry.TimeEntryTask.Plugins
{
    /// <summary>
    /// Plugin to roll up hx_hours and merge task descriptions from hx_timeentrytask records to the parent hx_timeentry.
    /// Triggered on Create/Update/Delete of hx_timeentrytask and always runs in Post_Op stage.
    /// </summary>
    public class RollUpHoursAmountDescription : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            tracingService.Trace("RollUpHoursAmountDescription: Execution started.");

            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            if (context == null)
            {
                tracingService.Trace("Context is null, exiting plugin.");
                return;
            }

            // Check that the plugin is executed on the hx_timeentrytask table.
            if (!string.Equals(context.PrimaryEntityName, "hx_timeentrytask", StringComparison.OrdinalIgnoreCase))
            {
                tracingService.Trace("Plugin executed on wrong entity: " + context.PrimaryEntityName);
                return;
            }

            // Only proceed for Create, Update, or Delete messages.
            string message = context.MessageName.ToLower();
            tracingService.Trace("Message: " + message);
            if (message != "create" && message != "update" && message != "delete")
            {
                tracingService.Trace("Message not supported, exiting plugin.");
                return;
            }

            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            Entity image = null;
            if (message == "delete")
            {
                if (!context.PreEntityImages.Contains("PreImage"))
                {
                    tracingService.Trace("PreImage not found for Delete event.");
                    return;
                }
                image = context.PreEntityImages["PreImage"];
                tracingService.Trace("Using PreImage for Delete event.");
            }
            else
            {
                if (!context.PostEntityImages.Contains("PostImage"))
                {
                    tracingService.Trace("PostImage not found for " + message + " event.");
                    return;
                }
                image = context.PostEntityImages["PostImage"];
                tracingService.Trace("Using PostImage for " + message + " event.");
            }

            if (image == null || !image.Contains("hx_timeentryid") || image["hx_timeentryid"] == null)
            {
                tracingService.Trace("hx_timeentryid lookup missing in the image, exiting plugin.");
                return;
            }

            EntityReference timeEntryRef = image["hx_timeentryid"] as EntityReference;
            if (timeEntryRef == null)
            {
                tracingService.Trace("Failed to cast hx_timeentryid to EntityReference.");
                return;
            }
            tracingService.Trace("TimeEntryId: " + timeEntryRef.Id);

            // Query hx_timeentrytask records related to the parent hx_timeentry.
            QueryExpression query = new QueryExpression("hx_timeentrytask")
            {
                ColumnSet = new ColumnSet("hx_hours", "hx_taskid", "hx_taskinput")
            };
            query.Criteria.AddCondition("hx_timeentryid", ConditionOperator.Equal, timeEntryRef.Id);
            tracingService.Trace("Executing query to retrieve hx_timeentrytask records.");
            EntityCollection taskRecords = service.RetrieveMultiple(query);
            tracingService.Trace("Retrieved " + taskRecords.Entities.Count + " hx_timeentrytask records.");

            decimal totalHours = 0m;
            List<Guid> taskIdList = new List<Guid>();

            // Loop through each hx_timeentrytask record.
            foreach (Entity record in taskRecords.Entities)
            {
                // Sum up hx_hours, treating null as 0.
                if (record.Contains("hx_hours") && record["hx_hours"] != null)
                {
                    totalHours += ((decimal)record["hx_hours"]);
                }
                // Collect unique hx_taskid values only if hx_taskinput is null or empty.
                if ((!record.Contains("hx_taskinput") || record["hx_taskinput"] == null || string.IsNullOrWhiteSpace(record["hx_taskinput"].ToString()))
                    && record.Contains("hx_taskid") && record["hx_taskid"] != null)
                {
                    EntityReference taskRef = record["hx_taskid"] as EntityReference;
                    if (taskRef != null && !taskIdList.Contains(taskRef.Id))
                    {
                        taskIdList.Add(taskRef.Id);
                    }
                }
            }
            tracingService.Trace("Total hours calculated: " + totalHours);
            tracingService.Trace("Unique task IDs count: " + taskIdList.Count);

            // Retrieve task records from the task table.
            Dictionary<Guid, Entity> taskDict = new Dictionary<Guid, Entity>();
            if (taskIdList.Count > 0)
            {
                QueryExpression taskQuery = new QueryExpression("task")
                {
                    ColumnSet = new ColumnSet("hx_tasknum", "subject")
                };
                // Convert the list of GUIDs to an object array for the In operator.
                object[] taskIds = taskIdList.Cast<object>().ToArray();
                taskQuery.Criteria.AddCondition("activityid", ConditionOperator.In, taskIds);
                tracingService.Trace("Executing query to retrieve task records.");
                EntityCollection tasks = service.RetrieveMultiple(taskQuery);
                tracingService.Trace("Retrieved " + tasks.Entities.Count + " task records.");
                foreach (Entity t in tasks.Entities)
                {
                    taskDict[t.Id] = t;
                }
            }

            // Build the merged description string in the format "(hx_tasknum) subject;" per task.
            System.Text.StringBuilder mergedDescription = new System.Text.StringBuilder();
            foreach (Entity record in taskRecords.Entities)
            {
                if (record.Contains("hx_taskinput") && record["hx_taskinput"] != null && !string.IsNullOrWhiteSpace(record["hx_taskinput"].ToString()))
                {
                    mergedDescription.AppendLine(record["hx_taskinput"].ToString() + ";");
                }
                else if (record.Contains("hx_taskid") && record["hx_taskid"] != null)
                {
                    EntityReference taskRef = record["hx_taskid"] as EntityReference;
                    if (taskRef != null && taskDict.ContainsKey(taskRef.Id))
                    {
                        Entity taskEntity = taskDict[taskRef.Id];
                        string taskNum = taskEntity.Contains("hx_tasknum") && taskEntity["hx_tasknum"] != null ? taskEntity["hx_tasknum"].ToString() : string.Empty;
                        string subject = taskEntity.Contains("subject") && taskEntity["subject"] != null ? taskEntity["subject"].ToString() : string.Empty;
                        mergedDescription.AppendLine($"{taskNum} {subject};");
                    }
                }
            }
            tracingService.Trace("Merged description created.");

            // Update the parent hx_timeentry record with the rolled-up hours and merged description.
            Entity updateEntity = new Entity("hx_timeentry")
            {
                Id = timeEntryRef.Id
            };
            updateEntity["hx_hours"] = totalHours;
            updateEntity["hx_name"] = string.Format("{0:F1} hours", totalHours);
            updateEntity["hx_description"] = mergedDescription.ToString().Trim();
            tracingService.Trace("Updating hx_timeentry record with rolled-up hours and description.");
            service.Update(updateEntity);
            tracingService.Trace("Update complete.");
        }
    }
}
