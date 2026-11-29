(function ($) {
    $.unitType = function (options) {
        // Default options
        var settings = $.extend({
            baseUrl: "/UnitType",
            formSelector: "#unittype-form",
            formContainer: ".js-unittype-form-container",
            gridSelector: "#unitTypeTable",
            gridContainer: ".js-unittype-grid-container",
            editSelector: ".js-unittype-edit, .js-grid-edit",
            saveSelector: ".js-unittype-save",
            selectAllSelector: "#unittype-check-all",
            deleteSelector: ".js-unittype-delete-confirm",
            deleteModal: "#unittype-delete-modal",
            finalDeleteSelector: ".js-unittype-delete",
            clearSelector: ".js-unittype-clear",
            topSelector: ".js-go",
            availabilitySelector: ".js-unittype-check-availability",
            haseFile: false,
            lastCodeSelector: "#lastCode",
            load: function () {

            }
        }, options);

        var saveUrl = settings.baseUrl + "/Setup";
        var deleteUrl = settings.baseUrl + "/Delete";
        var selectedItems = [];

        $(document).ready(function () {
            $('[data-toggle="tooltip"]').tooltip();
        });

        $(() => {
            if ($.gctlGrid) {
                $.gctlGrid.initFromModel({ gridId: 'unitTypeTable' });
            }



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
                $(settings.deleteSelector).data('id', id || '');
                if (!id) {
                    $(settings.selectAllSelector).prop('checked', false);
                    $(settings.gridSelector).find('tbody input[type="checkbox"]').prop('checked', false);
                }

                $("html, body").animate({ scrollTop: 0 }, 500);
            });

            // Save
            $("body").on("click", settings.saveSelector, function () {
                if (!validation()) return false;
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

                var ajaxOptions = {
                    url: url,
                    method: "POST",
                    data: data,
                    success: function (response) {
                        if (response.isSuccess) {
                            var $modalAncestor = $(settings.saveSelector).closest(".modal");
                            if ($modalAncestor.length && window.GcModal) {
                                GcModal.markSuccess($modalAncestor, response.lastCode);
                                GcModal.close($modalAncestor);
                            } else {
                                loadForm(saveUrl)
                                    .then((data) => {
                                        loadTable();
                                        $(settings.lastCodeSelector).val(response.lastCode);
                                    })
                                    .catch((error) => {
                                        console.log(error);
                                    });
                            }
                            toastr.success(response.message);
                        }
                        else {
                            toastr.error(response.message);
                            console.log(response);
                        }
                    }
                };
                if (settings.haseFile) {
                    ajaxOptions.processData = false;
                    ajaxOptions.contentType = false;
                }
                $.ajax(ajaxOptions);
            });

            $("body").on("click", settings.selectAllSelector, function () {
                $(`${settings.gridSelector} input:checkbox.checkbox, ${settings.gridSelector} input:checkbox.form-check-input, .checkBox`).prop('checked', $(this).prop('checked'));
            });

            function getDeleteModal() {
                var $m = $(settings.deleteModal);
                if ($m.length) return $m;
                $m = $("#deleteModal");
                if ($m.length) return $m;
                return $("#gcDeleteModal");
            }

            $("body").on("click", settings.deleteSelector, function (e) {
                e.preventDefault();
                selectedItems = [];
                var singleId = $(this).data('id');
                if (singleId) {
                    selectedItems.push(String(singleId));
                } else {
                    $(settings.gridSelector).find('tbody input[type="checkbox"]:checked').each(function () {
                        var val = $(this).val() || $(this).data('id');
                        if (val && !selectedItems.includes(String(val))) {
                            selectedItems.push(String(val));
                        }
                    });
                }

                if (selectedItems.length > 0) {
                    var $modal = getDeleteModal();
                    $modal.find('.title').html("Are you sure you want to delete these item(s)?");
                    $modal.modal("show");
                } else {
                    toastr.info("Please select at least one item.");
                }
            });

            $("body").on("click", `${settings.finalDeleteSelector}, .js-unittype-delete, .js-delete, .js-gc-delete-confirm`, function (e) {
                if (!selectedItems || selectedItems.length === 0) return;
                e.stopPropagation();
                e.preventDefault();
                e.stopImmediatePropagation();

                var $modal = getDeleteModal();
                $.ajax({
                    url: deleteUrl,
                    method: "POST",
                    contentType: "application/json",
                    data: JSON.stringify(selectedItems),
                    success: function (response) {
                        $modal.modal("hide");
                        if (response.isSuccess || response.success) {
                            toastr.success(response.message);
                            selectedItems = [];
                            $(settings.deleteSelector).data('id', '');
                            $(settings.selectAllSelector).prop('checked', false);
                            loadTable();
                            loadForm(saveUrl);
                        }
                        else {
                            toastr.error(response.message);
                            console.log(response);
                        }
                    },
                    error: function (xhr) {
                        $modal.modal("hide");
                        toastr.error(xhr.responseJSON?.message || "Error deleting records.");
                    }
                });
            });

            $("body").on("click", settings.topSelector, function (e) {
                e.preventDefault();
                $("html, body").animate({ scrollTop: 0 }, 500);
            });

        });

        function loadTable() {
            if ($.gctlGrid && typeof $.gctlGrid.reload === 'function') {
                $.gctlGrid.reload('unitTypeTable', false);
            } else if ($.fn.DataTable && $.fn.DataTable.isDataTable(settings.gridSelector)) {
                $(settings.gridSelector).DataTable().ajax.reload(null, false);
            }
        }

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

                        resolve(data);
                    },
                    error: function (error) {
                        reject(error);
                    },
                });
            });
        }

        function validation() {
            var name = $('#UnitTypeName').val();
            if (!name) {
                toastr.info('Enter Unit Type Name');
                $('#UnitTypeName').trigger('focus');
                return false;
            }
            return true;
        }
    };

}(jQuery));
