if (typeof Falk === "undefined") {
    Falk = {
        __namespace: true,
    };
}
if (typeof $ === "undefined") {
    $ = parent.$;
    Jquery = parent.Jquery;
}

Falk.QuoteRibbon = {

    CloneQuote: function (primaryControl) {

        const quoteId = primaryControl.data.entity.getId().replace(/[{}]/g, "");

        Xrm.Utility.showProgressIndicator("Cloning Quote...");

        const request = {

            entity: {
                entityType: "quote",
                id: quoteId
            },

            getMetadata: function () {
                return {
                    boundParameter: "entity",
                    parameterTypes: {
                        entity: {
                            typeName: "mscrm.quote",
                            structuralProperty: 5
                        }
                    },
                    operationType: 0,
                    operationName: "tbs_CloneQuote"
                };
            }
        };

        Xrm.WebApi.execute(request)
            .then(function (response) {

                console.log("Response Status:", response.status);

                if (!response.ok) {
                    throw new Error("Clone Quote API failed.");
                }

                if (response.status === 204) {
                    throw new Error("API returned no content. Verify Response Property configuration.");
                }

                return response.json();
            })
            .then(function (responseBody) {

                console.log("API Response:", responseBody);

                var newQuoteId = responseBody["ClonedQuoteId"];

                if (!newQuoteId) {
                    throw new Error("NewQuoteId not returned from API.");
                }

                Xrm.Utility.closeProgressIndicator();

                var entityFormOptions = {
                    entityName: "quote",
                    entityId: newQuoteId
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