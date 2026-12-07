if (typeof Falk === "undefined") {
    Falk = {
        __namespace: true,
    };
}
if (typeof $ === "undefined") {
    $ = parent.$;
    Jquery = parent.Jquery;
}

Falk.OpportunityRibbon = {

    CloneOpportunity: function (primaryControl) {

        const opportunityId = primaryControl.data.entity.getId().replace(/[{}]/g, "");

        Xrm.Utility.showProgressIndicator("Cloning Opportunity...");

        const request = {

            entity: {
                entityType: "opportunity",
                id: opportunityId
            },

            getMetadata: function () {
                return {
                    boundParameter: "entity",
                    parameterTypes: {
                        entity: {
                            typeName: "mscrm.opportunity",
                            structuralProperty: 5
                        }
                    },
                    operationType: 0,
                    operationName: "tbs_CloneOpportunity"
                };
            }
        };

        Xrm.WebApi.execute(request)
            .then(function (response) {

                console.log("Response Status:", response.status);

                if (!response.ok) {
                    throw new Error("Clone Opportunity API failed.");
                }

                if (response.status === 204) {
                    throw new Error("API returned no content. Verify Response Property configuration.");
                }

                return response.json();
            })
            .then(function (responseBody) {

                console.log("API Response:", responseBody);

                var newOpportunityId = responseBody["ClonedOpportunityId"];

                if (!newOpportunityId) {
                    throw new Error("NewOpportunityId not returned from API.");
                }

                Xrm.Utility.closeProgressIndicator();

                var entityFormOptions = {
                    entityName: "opportunity",
                    entityId: newOpportunityId
                };

                Xrm.Navigation.openForm(entityFormOptions);
            })
            .catch(function (error) {

                console.error(error);

                Xrm.Utility.closeProgressIndicator();

                Xrm.Navigation.openErrorDialog({
                    message: error.message
                });
            });
    }
};