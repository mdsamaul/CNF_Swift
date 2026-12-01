(function ($) {
    if (!$) return;

    $.cfDefShedYard = function (options) {

        //#region Default options

        var settings = $.extend({
            baseUrl: "/CfDefShedYard",
            formSelector: "#CfDefShedYard-form",
            formContainer: ".js-CfDefShedYard-form-container",
            gridSelector: "#CfDefShedYard-grid",
            gridContainer: ".js-CfDefShedYard-grid-container",
            editSelector: ".js-CfDefShedYard-edit",
            saveSelector: ".js-CfDefShedYard-save",
            selectAllSelector: "#CfDefShedYard-check-all",
            deleteSelector: ".js-CfDefShedYard-delete-confirm",
            deleteModal: "#CfDefShedYard-delete-modal",
            finalDeleteSelector: ".js-CfDefShedYard-delete",
            clearSelector: ".js-CfDefShedYard-clear",
            topSelector: ".js-go",
            availabilitySelector: ".js-CfDefShedYard-check-availability",
            lastCodeSelector: '#lastCode',
            load: function () { }
        }, options);

        var saveUrl = settings.baseUrl + "/Setup";
        var deleteUrl = settings.baseUrl + "/Delete";
        var selectedItems = [];

        $(document).ready(function () {
            $('[data-toggle="tooltip"]').tooltip();
        });

        //#endregion

        $(() => {
            if ($.gctlGrid) {
                $.gctlGrid.initFromModel({ gridId: 'CfDefShedYard-grid' });
            }

            loadTable();

            //#region editSelector & clearSelector

            $("body").on("click", `${settings.editSelector},${settings.clearSelector}`, function (e) {
                e.stopPropagation();
                e.preventDefault();
                e.stopImmediatePropagation();

                let id = $(this).data("id");
                let url = saveUrl + (id ? "/" + id : "");

                loadForm(url).then((data) => {
                    console.info("Form Loaded Successfully", data);
                }).catch((error) => {
                    console.error("Failed to load form", error);
                });

                $(settings.deleteSelector).data('id', id);
                $("html, body").animate({ scrollTop: 0 }, 500);
            });

            //#endregion

            //#region Save

            $("body").on("click", settings.saveSelector, function () {
                var self = this;
                if (!validation()) {
                    return false;
                }

                var $valid = $(settings.formSelector).valid();
                if (!$valid) {
                    return false;
                }

                var data = $(settings.formSelector).serialize();
                var url = $(settings.formSelector).attr("action") || saveUrl;

                $.ajax({
                    url: url,
                    method: "POST",
                    data: data,
                    success: function (response) {
                        if (response.isSuccess) {
                            toastr.success(response.message);

                            var $modalAncestor = $(self).closest(".modal");
                            if ($modalAncestor.length && window.GcModal) {
                                GcModal.markSuccess($modalAncestor, response.lastCode);
                                GcModal.close($modalAncestor);
                            } else {
                                loadForm(saveUrl).then(() => {
                                    loadTable();
                                });
                            }
                        } else {
                            toastr.error(response.message);
                        }
                    },
                    error: function () {
                        toastr.error("An error occurred while saving.");
                    }
                });
            });

            //#endregion

            //#region selectAllSelector & deleteSelector

            $("body").on("click", settings.selectAllSelector, function () {
                $(`${settings.gridSelector} input:checkbox.checkBox, ${settings.gridSelector} input:checkbox.checkbox`).prop('checked', $(this).prop('checked'));
            });

            $("body").on("click", settings.deleteSelector, function (e) {
                e.preventDefault();
                selectedItems = [];
                if ($(this).data('id')) {
                    selectedItems.push($(this).data('id'));
                } else {
                    $(`${settings.gridSelector} input:checkbox.checkBox:checked, ${settings.gridSelector} input:checkbox.checkbox:checked`).each(function () {
                        var val = $(this).val();
                        if (val && !selectedItems.includes(val)) {
                            selectedItems.push(val);
                        }
                    });
                }

                if (selectedItems.length > 0) {
                    $(settings.deleteModal).modal("show");
                } else {
                    toastr.info("Please select at least one item.");
                }
            });

            //#endregion

            //#region Delete & deleteModal

            $("body").on('show.bs.modal', settings.deleteModal, function () {
                var modal = $(this);
                modal.find('.title').html("Are you sure want to delete these items?");

                $("body").off("click", settings.finalDeleteSelector).on("click", settings.finalDeleteSelector, function (e) {
                    e.stopPropagation();
                    e.preventDefault();
                    e.stopImmediatePropagation();

                    $.ajax({
                        url: deleteUrl,
                        method: "POST",
                        contentType: "application/json",
                        data: JSON.stringify(selectedItems),
                        success: function (response) {
                            modal.modal("hide");
                            if (response.success) {
                                toastr.success(response.message);
                                selectedItems = [];
                                loadTable();
                                loadForm(saveUrl);
                            } else {
                                toastr.error(response.message);
                            }
                        },
                        error: function () {
                            modal.modal("hide");
                            toastr.error("An error occurred while deleting.");
                        }
                    });
                });

            }).on('hide.bs.modal', function () {
                $("body").off("click", settings.finalDeleteSelector);
            });

            //#endregion

            //#region topSelector

            $("body").on("click", settings.topSelector, function (e) {
                e.preventDefault();
                $("html, body").animate({ scrollTop: 0 }, 500);
            });

            //#endregion
        });

        //#region loadTable
        function loadTable() {
            if ($.fn.DataTable && $.fn.DataTable.isDataTable(settings.gridSelector)) {
                $(settings.gridSelector).DataTable().ajax.reload(null, false);
            }
        }
        //#endregion

        //#region loadForm
        function loadForm(url) {
            return new Promise((resolve, reject) => {
                $.ajax({
                    url: url,
                    type: 'GET',
                    cache: false,
                    success: function (data) {
                        $(settings.formContainer).empty();
                        $(settings.formContainer).html(data);
                        $.validator.unobtrusive.parse($(settings.formSelector));

                        if (typeof window.initCustomDropdowns === "function") {
                            window.initCustomDropdowns(settings.formContainer, true);
                        }

                        resolve(data);
                    },
                    error: function (error) {
                        reject(error);
                    }
                });
            });
        }
        //#endregion

        //#region validation
        function validation() {
            var val = $('#ShedYardName').val();
            if (!val || !val.trim()) {
                toastr.info('Enter Shed/Yard Name');
                $('#ShedYardName').trigger('focus');
                return false;
            }
            return true;
        }
        //#endregion

    };

}(typeof jQuery !== "undefined" ? jQuery : window.$));
