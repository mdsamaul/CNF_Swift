(function ($) {
    $.customerHandlingCharge = function (options) {

        //#region Default options

        var settings = $.extend({
            baseUrl: "/",
            formSelector: "#CustomerHandlingCharge-form",
            formContainer: ".js-CustomerHandlingCharge-form-container",
            gridSelector: "#CustomerHandlingCharge-grid",
            gridContainer: ".js-CustomerHandlingCharge-grid-container",
            editSelector: ".js-CustomerHandlingCharge-edit",
            saveSelector: ".js-CustomerHandlingCharge-save",
            selectAllSelector: "#CustomerHandlingCharge-check-all",
            deleteSelector: ".js-CustomerHandlingCharge-delete-confirm",
            deleteModal: "#CustomerHandlingCharge-delete-modal",
            finalDeleteSelector: ".js-CustomerHandlingCharge-delete",
            clearSelector: ".js-CustomerHandlingCharge-clear",
            topSelector: ".js-go",
            decimalSelector: ".js-CustomerHandlingCharge-decimalplaces",
            maxDecimalPlace: 5,
            showNagativeFormat: false,
            availabilitySelector: ".js-CustomerHandlingCharge-check-availability",
            haseFile: false,
            quickAddSelector: ".js-quick-add",
            quickAddModal: "#quickAddModal",
            lastCodeSelector: '#lastCode',
            load: function () {

            }
        }, options);

        var gridUrl = settings.baseUrl + "/grid";
        var saveUrl = settings.baseUrl + "/setup";
        var deleteUrl = settings.baseUrl + "/Delete";
        var selectedItems = [];

        $(document).ready(function () {
            $('[data-toggle="tooltip"]').tooltip();
        });

        //#endregion

        $(() => {
            if ($.gctlGrid) {
                $.gctlGrid.initFromModel({ gridId: 'CustomerHandlingCharge-grid' });
            }

            loadTable();

            //#region editSelector & clearSelector

            $("body").on("click", `${settings.editSelector},${settings.clearSelector}`, function (e) {
                e.stopPropagation();
                e.preventDefault();
                e.stopImmediatePropagation();

                let url = saveUrl + ($(this).data("id") ? "/" + $(this).data("id") : "");

                loadForm(url).then((data) => {
                    console.info("Form Loaded Successfully", data);
                }).catch((error) => {
                    console.error("Failed to load form", error);
                });

                var id = $(this).data('id');
                $(settings.deleteSelector).data('id', id);
                $("html, body").animate({ scrollTop: 0 }, 500);
            });

            //#endregion

            //#region Save

            $("body").on("click", settings.saveSelector, function () {

                var self = this;
                validation();
                var $valid = $(settings.formSelector).valid();
                if (!$valid) {
                    return false;
                }

                var data;
                if (settings.haseFile)
                    data = new FormData($(settings.formSelector)[0]);
                else
                    data = $(settings.formSelector).serialize();

                var url = $(settings.formSelector).attr("action");

                var options = {
                    url: url,
                    method: "POST",
                    data: data,
                    success: function (response) {
                        if (response.isSuccess) {
                            loadForm(saveUrl).then((data) => {
                                $(settings.lastCodeSelector).val(response.lastCode);
                                loadTable();
                                toastr.success(response.message);
                            }).catch((error) => {
                                console.error("Failed to load form", error);
                            });
                        } else {
                            toastr.error(response.message);
                        }
                    },
                    error: function () {
                        toastr.error("An error occurred during save.");
                    }
                };

                if (settings.haseFile) {
                    options.processData = false;
                    options.contentType = false;
                }

                $.ajax(options);
            });

            //#endregion

            //#region Delete Modal Confirmation

            $("body").on("click", settings.deleteSelector, function () {
                selectedItems = [];
                $(".checkBox:checked").each(function () {
                    selectedItems.push($(this).val());
                });

                if (selectedItems.length === 0) {
                    var singleId = $(this).data("id");
                    if (singleId) {
                        selectedItems.push(singleId);
                    }
                }

                if (selectedItems.length === 0) {
                    toastr.warning("Please select at least one item to delete.");
                    return;
                }

                var modal = $(settings.deleteModal);
                modal.find(".title").text(`Are you sure you want to delete ${selectedItems.length} item(s)?`);
                modal.modal("show");
            });

            $("body").on("click", settings.finalDeleteSelector, function () {
                $.ajax({
                    url: deleteUrl,
                    type: "POST",
                    contentType: "application/json",
                    data: JSON.stringify(selectedItems),
                    success: function (response) {
                        $(settings.deleteModal).modal("hide");
                        if (response.success) {
                            toastr.success(response.message);
                            loadForm(saveUrl);
                            loadTable();
                        } else {
                            toastr.error(response.message);
                        }
                    },
                    error: function () {
                        toastr.error("Delete failed.");
                    }
                });
            });

            //#endregion

            function loadTable() {
                var table = $("#CustomerHandlingCharge-grid").DataTable();
                if (table) {
                    table.ajax.reload(null, false);
                }
            }

            function loadForm(url) {
                return new Promise((resolve, reject) => {
                    $.ajax({
                        url: url,
                        type: "GET",
                        success: function (data) {
                            $(settings.formContainer).html(data);
                            validation();
                            resolve(data);
                        },
                        error: function (err) {
                            reject(err);
                        }
                    });
                });
            }

            function validation() {
                var form = $(settings.formSelector);
                form.removeData("validator");
                form.removeData("unobtrusiveValidation");
                $.validator.unobtrusive.parse(form);
            }

            $(document).on("click", "#CustomerHandlingCharge-grid tbody tr td:not(:first-child)", function () {
                var row = $(this).closest("tr");
                var id = row.find(".checkBox").val();
                if (id) {
                    loadForm(saveUrl + "/" + id);
                    $(settings.deleteSelector).data("id", id);
                }
            });
        });
    };
})(jQuery);
