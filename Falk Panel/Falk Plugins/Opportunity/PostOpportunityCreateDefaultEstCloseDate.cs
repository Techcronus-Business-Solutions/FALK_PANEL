using System;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Falk_Plugins.Opportunity
{
    public class PostOpportunityCreateDefaultEstCloseDate : IPlugin
    {
        private const int PostOperation = 40;

        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.MessageName != "Create" || context.PrimaryEntityName != "opportunity")
                return;

            try
            {
                if (context.Stage == PostOperation)
                {
                    IOrganizationServiceFactory factory =
                        (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
                    IOrganizationService service = factory.CreateOrganizationService(context.UserId);

                    HandlePostOperation(context, service, tracingService);
                }
            }
            catch (InvalidPluginExecutionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                tracingService.Trace("Opportunity Est. Close Date plugin error: {0}", ex.ToString());
                throw new InvalidPluginExecutionException(
                    "Error setting default Est. Close Date: " + ex.Message, ex);
            }
        }

        private void HandlePostOperation(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            Guid opportunityId = context.PrimaryEntityId;

            Entity opportunity = service.Retrieve(
                "opportunity",
                opportunityId,
                new ColumnSet("createdon", "estimatedclosedate"));

            tracingService.Trace("Stage 40. OpportunityId={0}, hasEstCloseDate={1}",
                opportunityId,
                opportunity.Contains("estimatedclosedate") && opportunity["estimatedclosedate"] != null);

            Entity update = new Entity("opportunity", opportunityId);

            // Set Est. Close Date (only fills if empty)
            SetDefaultEstCloseDate(opportunity, update, context, service, tracingService);

            if (update.Attributes.Count > 0)
            {
                service.Update(update);
                tracingService.Trace("Updated Opportunity {0} with default Est. Close Date.", opportunityId);
            }
        }

        private void SetDefaultEstCloseDate(
            Entity opportunity,
            Entity update,
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            bool hasEstCloseDate =
                opportunity.Contains("estimatedclosedate") &&
                opportunity["estimatedclosedate"] != null;

            if (hasEstCloseDate)
            {
                tracingService.Trace("Est. Close Date already populated. Skipping.");
                return;
            }

            DateTime createdOnUtc = opportunity.GetAttributeValue<DateTime>("createdon");
            DateTime createdLocal = ConvertToUserLocal(createdOnUtc, context, service, tracingService).Date;
            DateTime defaultEstCloseDate = createdLocal.AddDays(30);

            tracingService.Trace("Created On (user local date): {0}, Default Est. Close Date (+30 days): {1}",
                createdLocal, defaultEstCloseDate);

            update["estimatedclosedate"] = defaultEstCloseDate;
        }

        private DateTime ConvertToUserLocal(
            DateTime utcTime,
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            Entity userSettings = service.Retrieve(
                "usersettings",
                context.InitiatingUserId,
                new ColumnSet("timezonecode"));

            int? timeZoneCode = userSettings.GetAttributeValue<int?>("timezonecode");

            if (!timeZoneCode.HasValue)
            {
                tracingService.Trace("User time zone not found. Using UTC.");
                return utcTime;
            }

            LocalTimeFromUtcTimeRequest request = new LocalTimeFromUtcTimeRequest
            {
                TimeZoneCode = timeZoneCode.Value,
                UtcTime = utcTime
            };

            LocalTimeFromUtcTimeResponse response =
                (LocalTimeFromUtcTimeResponse)service.Execute(request);

            return response.LocalTime;
        }
    }
}