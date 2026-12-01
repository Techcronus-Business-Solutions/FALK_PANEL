using System;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Falk_Plugins.Quote
{
    public class PostQuoteCreateAutoNumberByOwnerPrefix : IPlugin
    {
        private const int PostOperation = 40;

        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.MessageName != "Create" || context.PrimaryEntityName != "quote")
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
                tracingService.Trace("Quote number plugin error: {0}", ex.ToString());
                throw new InvalidPluginExecutionException(
                    "Error generating Quote Number: " + ex.Message, ex);
            }
        }

        private void HandlePostOperation(
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            Guid quoteId = context.PrimaryEntityId;

            Entity quote = service.Retrieve(
                "quote",
                quoteId,
                new ColumnSet("tbs_quoteno", "tbs_iscopy", "revisionnumber",
                              "createdon", "effectivefrom", "effectiveto"));

            bool isCopy = quote.GetAttributeValue<bool?>("tbs_iscopy") ?? false;
            int revisionNumber = quote.GetAttributeValue<int?>("revisionnumber") ?? 0;

            tracingService.Trace("Stage 40. isCopy={0}, revision={1}, quoteno='{2}'",
                isCopy, revisionNumber, quote.GetAttributeValue<string>("tbs_quoteno"));

            // One update record for everything we change
            Entity update = new Entity("quote", quoteId);

            // 1) Effective From / To (only fills empty values)
            SetEffectiveDates(quote, update, context, service, tracingService);

            // 2) Quote number prefix (skipped on revise, same as before)
            bool isRevise = revisionNumber > 0 && !isCopy;
            if (isRevise)
            {
                tracingService.Trace("Revise detected. Quote number not changed.");
            }
            else
            {
                ApplyQuoteNumberPrefix(quote, update, context, service, tracingService);
            }

            if (update.Attributes.Count > 0)
            {
                service.Update(update);
            }
        }

        private void SetEffectiveDates(
            Entity quote,
            Entity update,
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            bool hasFrom = quote.Contains("effectivefrom") && quote["effectivefrom"] != null;
            bool hasTo = quote.Contains("effectiveto") && quote["effectiveto"] != null;

            if (hasFrom && hasTo)
                return;

            DateTime createdOnUtc = quote.GetAttributeValue<DateTime>("createdon");
            DateTime createdLocal = ConvertToUserLocal(createdOnUtc, context, service, tracingService).Date;

            tracingService.Trace("Created On (user local date): {0}", createdLocal);

            if (!hasFrom)
                update["effectivefrom"] = createdLocal;

            if (!hasTo)
                update["effectiveto"] = createdLocal.AddDays(30);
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

        private void ApplyQuoteNumberPrefix(
            Entity quote,
            Entity update,
            IPluginExecutionContext context,
            IOrganizationService service,
            ITracingService tracingService)
        {
            string autoNumber = quote.GetAttributeValue<string>("tbs_quoteno");

            if (string.IsNullOrWhiteSpace(autoNumber))
                throw new InvalidPluginExecutionException("Auto Number was not generated.");

            Entity user = service.Retrieve(
                "systemuser",
                context.InitiatingUserId,
                new ColumnSet("tbs_prefix"));

            string prefix = user.GetAttributeValue<string>("tbs_prefix");

            if (string.IsNullOrWhiteSpace(prefix))
                throw new InvalidPluginExecutionException(
                    "Prefix is not configured for the logged-in user.");

            // Already has the prefix, nothing to do
            if (autoNumber.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase))
                return;

            string finalQuoteNumber = prefix + "-" + autoNumber;
            tracingService.Trace("Final Quote Number: {0}", finalQuoteNumber);

            update["tbs_quoteno"] = finalQuoteNumber;
        }
    }
}