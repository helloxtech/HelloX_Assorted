using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace HelloX.Plugins.TimeEntry
{
    /// <summary>
    /// Plugin to update hx_invoice hx_subtotal based on hx_timeentry create, update and delete events.
    /// </summary>
    public class UpdateInvoice : IPlugin
    {
        /// <summary>
        /// Executes plugin logic for create, update, and delete events.
        /// </summary>
        /// <param name="serviceProvider">Service provider instance.</param>
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            tracingService.Trace("Entering UpdateInvoice plugin.");
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            string messageName = context.MessageName.ToLower();
            tracingService.Trace("MessageName: " + messageName);
            Entity preImage = null;
            Entity target = null;
            Entity postImage = null;

            if (context.PreEntityImages.Contains("PreImage"))
            {
                preImage = context.PreEntityImages["PreImage"];
                tracingService.Trace("PreImage retrieved.");
            }
            if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity)
            {
                target = (Entity)context.InputParameters["Target"];
                tracingService.Trace("Target retrieved.");
            }
            if (messageName == "update")
            {
                if (context.PostEntityImages.Contains("PostImage"))
                {
                    postImage = context.PostEntityImages["PostImage"];
                    tracingService.Trace("PostImage retrieved.");
                }
            }

            if (messageName == "create")
            {
                tracingService.Trace("Processing Create event.");
                ProcessCreate(service, target, tracingService);
            }
            else if (messageName == "update")
            {
                tracingService.Trace("Processing Update event.");
                ProcessUpdate(service, preImage, postImage, tracingService);
            }
            else if (messageName == "delete")
            {
                tracingService.Trace("Processing Delete event.");
                ProcessDelete(service, preImage, tracingService);
            }
            tracingService.Trace("Exiting UpdateInvoice plugin.");
        }

        /// <summary>
        /// Processes the create event.
        /// </summary>
        /// <param name="service">IOrganizationService instance.</param>
        /// <param name="target">Target entity from the event.</param>
        /// <param name="tracingService">Tracing service instance.</param>
        private void ProcessCreate(IOrganizationService service, Entity target, ITracingService tracingService)
        {
            tracingService.Trace("Entered ProcessCreate.");
            if (target == null)
            {
                tracingService.Trace("Target is null. Exiting ProcessCreate.");
                return;
            }
            if (!target.Contains("hx_invoiceid") || target["hx_invoiceid"] == null)
            {
                tracingService.Trace("hx_invoiceid not found or null. Exiting ProcessCreate.");
                return;
            }
            EntityReference invoiceRef = target.GetAttributeValue<EntityReference>("hx_invoiceid");
            tracingService.Trace("InvoiceId: " + invoiceRef.Id);
            if (!target.Contains("hx_totalamount") || target["hx_totalamount"] == null)
            {
                tracingService.Trace("hx_totalamount not found or null. Exiting ProcessCreate.");
                return;
            }
            Money totalAmount = target.GetAttributeValue<Money>("hx_totalamount");
            tracingService.Trace("TotalAmount: " + totalAmount.Value);
            UpdateInvoiceSubtotal(service, invoiceRef, totalAmount, true, tracingService);
            tracingService.Trace("Exiting ProcessCreate.");
        }

        /// <summary>
        /// Processes the update event using PostImage instead of Target.
        /// </summary>
        /// <param name="service">IOrganizationService instance.</param>
        /// <param name="preImage">PreImage entity.</param>
        /// <param name="postImage">PostImage entity from the event.</param>
        /// <param name="tracingService">Tracing service instance.</param>
        private void ProcessUpdate(IOrganizationService service, Entity preImage, Entity postImage, ITracingService tracingService)
        {
            tracingService.Trace("Entered ProcessUpdate.");
            if (postImage == null)
            {
                tracingService.Trace("PostImage is null. Exiting ProcessUpdate.");
                return;
            }

            EntityReference preInvoiceRef = (preImage != null && preImage.Contains("hx_invoiceid") && preImage["hx_invoiceid"] != null) ?
                preImage.GetAttributeValue<EntityReference>("hx_invoiceid") : null;
            EntityReference postInvoiceRef = (postImage.Contains("hx_invoiceid") && postImage["hx_invoiceid"] != null) ?
                postImage.GetAttributeValue<EntityReference>("hx_invoiceid") : null;

            if ((preInvoiceRef == null && postInvoiceRef != null) ||
                (preInvoiceRef != null && postInvoiceRef == null) ||
                (preInvoiceRef != null && postInvoiceRef != null && preInvoiceRef.Id != postInvoiceRef.Id))
            {
                tracingService.Trace("Invoice reference changed.");
                if (preInvoiceRef != null)
                {
                    Money preTotal = (preImage.Contains("hx_totalamount") && preImage["hx_totalamount"] != null) ?
                        preImage.GetAttributeValue<Money>("hx_totalamount") : new Money(0);
                    tracingService.Trace("Subtracting PreImage TotalAmount: " + preTotal.Value + " from InvoiceId: " + preInvoiceRef.Id);
                    UpdateInvoiceSubtotal(service, preInvoiceRef, preTotal, false, tracingService);
                }
                if (postInvoiceRef != null && postImage.Contains("hx_totalamount") && postImage["hx_totalamount"] != null)
                {
                    Money postTotal = postImage.GetAttributeValue<Money>("hx_totalamount");
                    tracingService.Trace("Adding PostImage TotalAmount: " + postTotal.Value + " to InvoiceId: " + postInvoiceRef.Id);
                    UpdateInvoiceSubtotal(service, postInvoiceRef, postTotal, true, tracingService);
                }
            }
            else if (postInvoiceRef != null)
            {
                Money preTotal = (preImage != null && preImage.Contains("hx_totalamount") && preImage["hx_totalamount"] != null) ?
                    preImage.GetAttributeValue<Money>("hx_totalamount") : new Money(0);
                Money postTotal = (postImage.Contains("hx_totalamount") && postImage["hx_totalamount"] != null) ?
                    postImage.GetAttributeValue<Money>("hx_totalamount") : new Money(0);
                if (preTotal.Value != postTotal.Value)
                {
                    tracingService.Trace("hx_totalamount changed. Subtracting PreImage TotalAmount: " + preTotal.Value + " and adding PostImage TotalAmount: " + postTotal.Value + " for InvoiceId: " + postInvoiceRef.Id);
                    UpdateInvoiceSubtotal(service, postInvoiceRef, preTotal, false, tracingService);
                    UpdateInvoiceSubtotal(service, postInvoiceRef, postTotal, true, tracingService);
                }
            }
            tracingService.Trace("Exiting ProcessUpdate.");
        }

        /// <summary>
        /// Processes the delete event.
        /// </summary>
        /// <param name="service">IOrganizationService instance.</param>
        /// <param name="preImage">PreImage entity.</param>
        /// <param name="tracingService">Tracing service instance.</param>
        private void ProcessDelete(IOrganizationService service, Entity preImage, ITracingService tracingService)
        {
            tracingService.Trace("Entered ProcessDelete.");
            if (preImage == null)
            {
                tracingService.Trace("PreImage is null. Exiting ProcessDelete.");
                return;
            }
            if (!preImage.Contains("hx_invoiceid") || preImage["hx_invoiceid"] == null)
            {
                tracingService.Trace("hx_invoiceid not found or null in PreImage. Exiting ProcessDelete.");
                return;
            }
            EntityReference invoiceRef = preImage.GetAttributeValue<EntityReference>("hx_invoiceid");
            tracingService.Trace("InvoiceId: " + invoiceRef.Id);
            Money totalAmount = (preImage.Contains("hx_totalamount") && preImage["hx_totalamount"] != null) ?
                preImage.GetAttributeValue<Money>("hx_totalamount") : new Money(0);
            tracingService.Trace("TotalAmount: " + totalAmount.Value);
            UpdateInvoiceSubtotal(service, invoiceRef, totalAmount, false, tracingService);
            tracingService.Trace("Exiting ProcessDelete.");
        }

        /// <summary>
        /// Updates the hx_subtotal field of the hx_invoice record.
        /// </summary>
        /// <param name="service">IOrganizationService instance.</param>
        /// <param name="invoiceRef">Invoice entity reference.</param>
        /// <param name="amount">Amount to add or subtract.</param>
        /// <param name="isAddition">True to add, false to subtract.</param>
        /// <param name="tracingService">Tracing service instance.</param>
        private void UpdateInvoiceSubtotal(IOrganizationService service, EntityReference invoiceRef, Money amount, bool isAddition, ITracingService tracingService)
        {
            tracingService.Trace("Entered UpdateInvoiceSubtotal for InvoiceId: " + invoiceRef.Id);
            Entity invoice = service.Retrieve(invoiceRef.LogicalName, invoiceRef.Id, new ColumnSet("hx_subtotal"));
            Money currentSubtotal = (invoice.Contains("hx_subtotal") && invoice["hx_subtotal"] != null) ?
                invoice.GetAttributeValue<Money>("hx_subtotal") : new Money(0);
            decimal newSubtotalValue = isAddition ? currentSubtotal.Value + amount.Value : currentSubtotal.Value - amount.Value;
            tracingService.Trace("CurrentSubtotal: " + currentSubtotal.Value + ", Amount: " + amount.Value + ", NewSubtotal: " + newSubtotalValue);
            invoice["hx_subtotal"] = new Money(newSubtotalValue);
            service.Update(invoice);
            tracingService.Trace("Exiting UpdateInvoiceSubtotal.");
        }
    }
}
