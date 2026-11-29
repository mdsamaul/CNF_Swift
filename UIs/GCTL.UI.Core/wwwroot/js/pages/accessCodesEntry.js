(function ($) {
    $.accessCodeEntries = function (options) {
        const settings = $.extend({
            isModal: false,
            onSaved: function (id) { },
            onDelete: function () { },
            load: function () { }
        }, options);

        // Selectors
        const selectors = {
            grid: '#access-code-grid',
            form: '#access-code-form',
            checkAll: '#access-code-check-all',
            btnSave: '.js-access-code-save, #js-access-code-save',
            btnDelete: '.js-access-code-delete-confirm, #js-access-code-delete-confirm',
            btnClear: '.js-access-code-clear, #js-access-code-clear',
            inputCode: '.js-access-code',
            inputName: '.js-access-code-name',
            selectScope: '.js-access-scope',
            hiddenLastCode: 'input[name="lastCode"]'
        };

        let dataTable;

        const initialize = () => {
            initGrid();
            bindEvents();
        };

        const initGrid = () => {
            if (!$(selectors.grid).length) return;
            dataTable = $(selectors.grid).DataTable({
                ajax: {
                    url: '/menuTab/GetAccessListTable',
                    type: 'GET',
                    dataSrc: function (json) {
                        return json.data || json || [];
                    }
                },
                dom: '<"d-flex justify-content-between align-items-center mb-2"lf>rt<"d-flex justify-content-between align-items-center mt-2"ip>',
                columns: [
                    {
                        data: 'accessCodeId',
                        orderable: false,
                        className: 'text-center px-0 no-sort',
                        width: "40px",
                        render: function (data) {
                            return `<input type="checkbox" class="js-grid-checkbox" value="${data}" />`;
                        }
                    },
                    {
                        data: 'accessCodeId',
                        className: "text-center",
                        render: function (data) {
                            return `<button type="button" class="btn btn-link p-0 access-code-id-btn" data-id="${data}">${data}</button>`;
                        }
                    },
                    { data: 'accessCodeName' }
                ],
                columnDefs: [
                    {
                        targets: [0],
                        orderable: false,
                        createdCell: function (td) {
                            $(td).html(`<div class="d-flex align-items-center justify-content-center px-0">${$(td).html()}</div>`);
                        }
                    }
                ],
                lengthChange: true,
                pageLength: 10,
                lengthMenu: [[10, 25, 50, -1], [10, 25, 50, "All"]],
                autoWidth: false,
                responsive: true,
                fixedHeader: true,
                order: [[1, "desc"]],
                bDestroy: true,
            });
        };

        const bindEvents = () => {
            $(document).off('click.acSave', selectors.btnSave).on('click.acSave', selectors.btnSave, function (e) {
                e.preventDefault();
                saveAccessCode();
            });

            $(document).off('click.acDel', selectors.btnDelete).on('click.acDel', selectors.btnDelete, function (e) {
                e.preventDefault();
                deleteSelected();
            });

            $(document).off('click.acClr', selectors.btnClear).on('click.acClr', selectors.btnClear, function (e) {
                e.preventDefault();
                clearForm();
            });

            $(selectors.checkAll).off('change').on('change', function () {
                $('.js-grid-checkbox').prop('checked', $(this).prop('checked'));
            });

            $(document).off('click.acRow', ".access-code-id-btn").on('click.acRow', ".access-code-id-btn", function () {
                const row = $(this).closest('tr');
                if (dataTable) {
                    const data = dataTable.row(row).data();
                    if (data) {
                        fillForm(data);
                    }
                }
            });
        };

        const saveAccessCode = () => {
            const $form = $(selectors.form);
            if (!$form.length) return;

            if (window.jQuery && $.validator && $.validator.unobtrusive) {
                $.validator.unobtrusive.parse($form);
            }

            const codeId = $form.find(selectors.inputCode).val() ? $form.find(selectors.inputCode).val().trim() : '';
            const codeName = $form.find(selectors.inputName).val() ? $form.find(selectors.inputName).val().trim() : '';

            if (!codeId || !codeName) {
                if (window.toastr) {
                    toastr.warning("Access Code Id and Name are required.");
                } else {
                    alert("Access Code Id and Name are required.");
                }
                return;
            }

            if (typeof $form.valid === 'function' && !$form.valid()) {
                return;
            }

            const formData = $form.serialize();

            $.ajax({
                url: '/MenuTab/AccessCodeSetup',
                type: 'POST',
                data: formData,
                success: function (response) {
                    if (response.isSuccess || response.success) {
                        const msg = response.message || "Saved successfully";
                        if (window.toastr) {
                            toastr.success(msg);
                        } else {
                            alert(msg);
                        }
                        if (settings.isModal && typeof settings.onSaved === 'function') {
                            const savedId = response.lastCode || codeId;
                            settings.onSaved(savedId);
                            return;
                        }
                        clearForm();
                        if (dataTable) dataTable.ajax.reload();
                    } else {
                        const msg = response.message || "Failed to save";
                        if (window.toastr) {
                            toastr.error(msg);
                        } else {
                            alert("Error: " + msg);
                        }
                    }
                },
                error: function (xhr) {
                    const msg = (xhr.responseJSON && xhr.responseJSON.message) ? xhr.responseJSON.message : "An error occurred on the server.";
                    if (window.toastr) {
                        toastr.error(msg);
                    } else {
                        alert(msg);
                    }
                }
            });
        };

        const deleteSelected = () => {
            const selectedIds = [];
            $('.js-grid-checkbox:checked').each(function () {
                selectedIds.push($(this).val());
            });

            if (selectedIds.length === 0) {
                if (window.toastr) {
                    toastr.info('Please select at least one item to delete.');
                } else {
                    alert('Please select at least one item to delete.');
                }
                return;
            }

            if (confirm(`Are you sure you want to delete ${selectedIds.length} items?`)) {
                $.ajax({
                    url: '/menuTab/DeleteAccessCodes',
                    type: 'POST',
                    contentType: 'application/json',
                    data: JSON.stringify(selectedIds),
                    success: function (response) {
                        if (settings.isModal && typeof settings.onDelete === 'function') {
                            settings.onDelete();
                            return;
                        }
                        if (window.toastr) {
                            toastr.success('Deleted successfully!');
                        } else {
                            alert('Deleted successfully!');
                        }
                        $(selectors.checkAll).prop('checked', false);
                        if (dataTable) dataTable.ajax.reload();
                        clearForm();
                    },
                    error: function (xhr) {
                        if (window.toastr) {
                            toastr.error('Error occurred while deleting.');
                        } else {
                            alert('Error occurred while deleting.');
                        }
                    }
                });
            }
        };

        const fillForm = (data) => {
            if (!data) return;
            $(selectors.inputCode).val(data.accessCodeId || '');
            $(selectors.inputName).val(data.accessCodeName || '');
            if (data.userType) {
                $(selectors.selectScope).val(data.userType);
            }
            $(selectors.hiddenLastCode).val(data.accessCodeId || '');
        };

        const clearForm = () => {
            const $f = $(selectors.form);
            if ($f.length && $f[0].reset) {
                $f[0].reset();
            }
            $(selectors.hiddenLastCode).val('');
            $(selectors.inputCode).prop('readonly', false);
            if (typeof $f.validate === 'function' && $f.data('validator')) {
                $f.validate().resetForm();
            }
        };

        initialize();
    };
})(jQuery);
