(function ($) {
    $.relationships = function (options) {
        // Default options
        var settings = $.extend({
            baseUrl: "/",
            formSelector: "#Relationships-form",
            formContainer: ".js-Relationships-form-container",
            gridSelector: "#relationshipsTable",
            gridContainer: ".js-Relationships-grid-container",
            editSelector: ".js-Relationships-edit",
            saveSelector: ".js-Relationships-save",
            selectAllSelector: "#Relationships-check-all",
            deleteSelector: ".js-Relationships-delete-confirm",
            deleteModal: "#Relationships-delete-modal",
            finalDeleteSelector: ".js-Relationships-delete",
            clearSelector: ".js-Relationships-clear",
            topSelector: ".js-go",
            decimalSelector: ".js-Relationships-decimalplaces",
            maxDecimalPlace: 5,
            showNagativeFormat: false,
            availabilitySelector: ".js-Relationships-check-duplicateName",
            haseFile: false,
            quickAddSelector: ".js-quick-add",
            quickAddModal: "#quickAddModal",
            lastCodeSelector: '#lastCode',
            load: function () { }
        }, options);

        var baseControllerNameUrl = "/Relationships";
        var testSave = baseControllerNameUrl + "/Setup";
        var nextCodeULR = baseControllerNameUrl + "/GenerateNextCode";
        var loadTableURL = baseControllerNameUrl + "/GetTableData";
        var deleteURL = baseControllerNameUrl + "/Delete";
        var getById = baseControllerNameUrl + "/Index";
        var duplicateCheckURL = baseControllerNameUrl + "/CheckAvailability";

        $(document).ready(function () {
            $('[data-toggle="tooltip"]').tooltip();
        });

        var selectedItems = [];

        $(() => {
            initialize();

            // Save button click event
            $("body").on('click', settings.saveSelector, function () {
                validation();
                $(settings.formSelector).submit();
            });

            // Form submission event

            $("body").on('submit', settings.formSelector, function (e) {
                e.preventDefault();
                var form = $(this)[0];
                var formData = new FormData(form);
                var actionUrl = $(this).attr('action');

                $.ajax({
                    type: 'POST',
                    url: actionUrl,
                    data: formData,
                    contentType: false,
                    processData: false,
                    success: function (result) {
                        if (result.noSavePermission || result.noUpdatePermission || result.isDuplicate) {

                            toastr.warning(result.message);
                        }
                        else if (result.isSuccess) {
                            $(settings.gridContainer).html(result.html);
                            $(settings.lastCodeSelector).val(result.lastCode);
                           // alert(result.lastCode);
                            initialize();

                            toastr.success(result.message);
                        } else {
                            $(settings.formSelector).html(result);
                            initialize();
                        }
                    },
                    error: function () {
                        toastr.error('An error occurred while saving Relationship data.');
                    }
                });
            });



            // Availability check
            //$("body").on("keyup", settings.availabilitySelector, function () {
            //    var self = $(this);
            //    let code = $(".js-RelationshipCode-code").val();
            //    let name = self.val();

            //    $.ajax({
            //        url: duplicateCheckURL,
            //        method: "POST",
            //        data: { code: code, name: name },
            //        success: function (response) {
            //            console.log(response);
            //            if (response.isSuccess) {
            //                toastr.error(response.message);
            //            }
            //        }
            //    });
            //});

            //


            // Edit leave type
            $("body").on('click', settings.editSelector, function () {
                var id = $(this).data('id');
                $.get(getById, { id: id }, function (result) {

                    $(settings.formSelector).html($(result).find(settings.formSelector).html());
                    $(settings.saveSelector).html('<i class="fas fa-edit"></i> Update');
                    $(settings.formSelector).attr('action', testSave);
                    $(settings.deleteSelector).data('id', id);
                }).fail(function () {
                    toastr.error('Error Job RelationShip details. Please try again.');
                });
            });

            //
            // Select all checkboxes
            $("body").on('click', settings.selectAllSelector, function () {
                $(`${settings.gridSelector} input:checkbox.checkbox, ${settings.gridSelector} input:checkbox.form-check-input, .checkBox`).prop('checked', $(this).prop('checked'));
            });

            function getDeleteModal() {
                var $m = $(settings.deleteModal);
                if ($m.length) return $m;
                $m = $("#deleteModal");
                if ($m.length) return $m;
                return $("#gcDeleteModal");
            }

            // Delete confirmation
            $("body").on('click', settings.deleteSelector, function (e) {
                e.preventDefault();
                var selectedIds = [];

                // Check if was clicked from the edit button
                if ($(this).data('id')) {
                    var editCode = $(this).data('id');
                    selectedIds.push(String(editCode));
                } else {
                    // Otherwise, collect all selected checkboxes' IDs for bulk deletion
                    $(settings.gridSelector).find('tbody input[type="checkbox"]:checked').each(function () {
                        var val = $(this).val() || $(this).data('id');
                        if (val && !selectedIds.includes(String(val))) {
                            selectedIds.push(String(val));
                        }
                    });
                }

                if (selectedIds.length === 0) {
                    toastr.info('Please select at least one Relationship to delete.');
                    return;
                }

                var $modal = getDeleteModal();
                $modal.find('.title').html("Are you sure you want to delete these item(s)?");
                $modal.find(`${settings.finalDeleteSelector}, .js-delete, .js-gc-delete-confirm`).data('ids', selectedIds);
                $modal.modal('show');
            });

            // Final delete action
            $("body").on('click', `${settings.finalDeleteSelector}, .js-Relationships-delete, .js-delete, .js-gc-delete-confirm`, function (e) {
                e.preventDefault();
                var $modal = getDeleteModal();
                var selectedIds = $(this).data('ids') || selectedItems;

                if (!selectedIds || selectedIds.length === 0) return;

                $.ajax({
                    type: 'POST',
                    url: deleteURL,
                    contentType: 'application/json',
                    data: JSON.stringify(selectedIds),
                    success: function (result) {
                        $modal.modal('hide');
                        if (result.success || result.isSuccess) {
                            $(settings.deleteSelector).data('id', '');
                            $(settings.selectAllSelector).prop('checked', false);
                            initialize();
                            toastr.success(result.message);
                        } else {
                            if (result.refSuccess) {
                                toastr.warning(result.message, 'Warning');
                            } else {
                                toastr.error(result.message, 'Error');
                            }
                        }
                    },
                    error: function (xhr) {
                        $modal.modal('hide');
                        toastr.error(xhr.responseJSON?.message || 'An error occurred during deletion.');
                    }
                });
            });

            //
        });

        // Initialization function
        function initialize() {

            GenerateNextCode();
            loadTable();
            ResetForm();

        }

        // Load leave types list
        function loadTable() {
            if ($.gctlGrid && typeof $.gctlGrid.reload === 'function') {
                $.gctlGrid.reload('relationshipsTable', false);
            } else if ($.fn.DataTable && $.fn.DataTable.isDataTable(settings.gridSelector)) {
                $(settings.gridSelector).DataTable().ajax.reload(null, false);
            }
        }

        // Data table initialization function
        function dataTable() {
            $(settings.gridSelector).DataTable({
                responsive: true,
                pageLength: 10,
                destroy: true,
                lengthMenu: [5, 10, 25, 50, 100],
            });
        }

        function GenerateNextCode() {
            $('#RelationshipCode').val('');
            $.ajax({
                type: 'GET',
                url: nextCodeULR,
                success: function (result) {
                    $('#RelationshipCode').val(result);
                },
                error: function () {
                    toastr.error('An error occurred while generating the next code.');
                }
            });
        }

        function ResetForm() {

            $(settings.formSelector)[0].reset();
            $('#RelationshipCode').val('');
            $('#AutoId').val('');
            $('#Relationship').val('');
            $('#ShortName').val('');
            $('#LdateModifyHide').hide();
            $(settings.saveSelector).html('<i class="fas fa-save"></i> Save');
            $('.text-danger').text('');
            $(settings.formSelector).attr('action', testSave);
            GenerateNextCode();

        }

        // Clear form on click
        $(document).on('click', settings.clearSelector, function () {
            ResetForm();
        });

        // Validation function
        function validation() {

            var Relationship = $('#Relationship').val();

            if (!Relationship) {
                toastr.info('Enter RelationShip');
                $('#Relationship').trigger('focus')
                return false;
            }

            return true;
        }
    }

}(jQuery));