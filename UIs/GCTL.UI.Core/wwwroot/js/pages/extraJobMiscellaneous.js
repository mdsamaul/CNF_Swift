window.gctlRenderers = window.gctlRenderers || {};
window.gctlRenderers.ejmFormatDecimal = function (data) {
    return data != null ? parseFloat(data).toFixed(2) : '0.00';
};

$(function () {
    let entryRows = []; // { jobNo, quantity, weight, epzcustomHandaling, loadingUnloadingBill }
    let isEditMode = false;
    let jobTable = null;
    let savedTable = null;

    function apiUrl(action) {
        const path = '/ExtraJobMiscellaneous/' + action;
        return (window.resolveUrl && typeof window.resolveUrl === 'function')
            ? window.resolveUrl(path)
            : path;
    }

    if (typeof window.initCustomDropdowns === 'function') {
        window.initCustomDropdowns(document, false);
    }

    // Ensure Accounts Name remains disabled like legacy
    $('#AccountsName').prop('disabled', true);
    const $accWrapper = $('#AccountsName').nextAll('.custom-dd-wrapper').first();
    if ($accWrapper.length) {
        $accWrapper.css({ 'pointer-events': 'none', 'opacity': '0.65' });
    }

    if (typeof flatpickr === 'function') {
        flatpickr('#Ejmdate', {
            dateFormat: 'd/m/Y',
            allowInput: true
        });
    }

    function escapeHtml(val) {
        return $('<div>').text(val == null ? '' : String(val)).html();
    }

    function hasJob(jobNo) {
        return entryRows.some(r => r.jobNo === jobNo);
    }

    function renderEntryRows() {
        const tbody = $('#entryJobsBody');
        tbody.empty();

        if (entryRows.length === 0) {
            tbody.append(`
                <tr>
                    <td colspan="7" class="text-center text-muted py-3">
                        Select job(s) from Job Entry Lists to add rows here.
                    </td>
                </tr>
            `);
            return;
        }

        entryRows.forEach(function (row, idx) {
            const epzVal = row.epzcustomHandaling != null ? row.epzcustomHandaling : 0;
            const loadVal = row.loadingUnloadingBill != null ? row.loadingUnloadingBill : 0;
            tbody.append(`
                <tr data-job="${escapeHtml(row.jobNo)}">
                    <td class="text-center">${idx + 1}</td>
                    <td class="fw-semibold">${escapeHtml(row.jobNo)}</td>
                    <td>${escapeHtml(row.quantity || '')}</td>
                    <td>${escapeHtml(row.weight || '')}</td>
                    <td>
                        <input type="number" step="0.01" min="0"
                               class="form-control form-control-sm text-end entry-epz-input"
                               data-index="${idx}" value="${epzVal}" />
                    </td>
                    <td>
                        <input type="number" step="0.01" min="0"
                               class="form-control form-control-sm text-end entry-load-input"
                               data-index="${idx}" value="${loadVal}" />
                    </td>
                    <td class="text-center">
                        <button type="button" class="btn btn-sm btn-outline-danger py-0 px-2 entry-remove-btn" data-index="${idx}">
                            Delete
                        </button>
                    </td>
                </tr>
            `);
        });
    }

    function syncJobCheckboxes() {
        $('#jobEntryTable .job-select-chk').each(function () {
            const val = $(this).val();
            const checked = hasJob(val);
            $(this).prop('checked', checked);
            $(this).closest('tr').toggleClass('selected-row', checked);
        });
    }

    if ($.gctlGrid) {
        jobTable = $.gctlGrid.initFromModel({
            gridId: 'jobEntryTable',
            pageLength: 10,
            ajaxData: function (d) {
                d.searchTerm = $('#JobSearchInput').val() || '';
                d.customerId = $('#JobCustomerFilter').val() || '';
                d.expenseTypeId = $('#JobExpenseTypeFilter').val() || '';
            },
            extraOptions: {
                drawCallback: function () {
                    syncJobCheckboxes();
                }
            }
        });

        savedTable = $.gctlGrid.initFromModel({
            gridId: 'savedEjmTable',
            pageLength: 10
        });
    }

    renderEntryRows();

    let searchTimer = null;
    $('#JobSearchInput').on('keyup', function () {
        clearTimeout(searchTimer);
        searchTimer = setTimeout(function () {
            if (jobTable) jobTable.ajax.reload();
        }, 300);
    });

    $('#JobCustomerFilter, #JobExpenseTypeFilter').on('change', function () {
        if (jobTable) jobTable.ajax.reload();
    });

    $('#jobEntryTable').on('change', '.job-select-chk', function () {
        const rowData = jobTable ? jobTable.row($(this).closest('tr')).data() : null;
        const jobNo = $(this).val();

        if (isEditMode) {
            if (this.checked) {
                const existingEpz = entryRows.length ? entryRows[0].epzcustomHandaling : 0;
                const existingLoad = entryRows.length ? entryRows[0].loadingUnloadingBill : 0;
                entryRows = [{
                    jobNo: jobNo,
                    quantity: rowData ? rowData.quantity : '',
                    weight: rowData ? rowData.weight : '',
                    epzcustomHandaling: existingEpz,
                    loadingUnloadingBill: existingLoad
                }];
                $('#jobEntryTable .job-select-chk').not(this).prop('checked', false).closest('tr').removeClass('selected-row');
            } else {
                entryRows = [];
            }
        } else {
            if (this.checked) {
                if (!hasJob(jobNo)) {
                    entryRows.push({
                        jobNo: jobNo,
                        quantity: rowData ? rowData.quantity : '',
                        weight: rowData ? rowData.weight : '',
                        epzcustomHandaling: 0,
                        loadingUnloadingBill: 0
                    });
                }
            } else {
                entryRows = entryRows.filter(r => r.jobNo !== jobNo);
            }
        }
        renderEntryRows();
    });

    $('#entryJobsBody').on('input change', '.entry-epz-input', function () {
        const idx = parseInt($(this).data('index'), 10);
        if (entryRows[idx]) {
            entryRows[idx].epzcustomHandaling = parseFloat($(this).val()) || 0;
        }
    });

    $('#entryJobsBody').on('input change', '.entry-load-input', function () {
        const idx = parseInt($(this).data('index'), 10);
        if (entryRows[idx]) {
            entryRows[idx].loadingUnloadingBill = parseFloat($(this).val()) || 0;
        }
    });

    $('#entryJobsBody').on('click', '.entry-remove-btn', function () {
        const idx = parseInt($(this).data('index'), 10);
        const removed = entryRows[idx];
        entryRows.splice(idx, 1);
        renderEntryRows();
        if (removed) {
            syncJobCheckboxes();
        }
    });

    $('#savedEjmTable').on('click', '.ejm-edit-link', function (e) {
        e.preventDefault();
        const ejmid = $(this).data('id');
        $.get(apiUrl('GetById'), { ejmid: ejmid })
            .done(function (res) {
                isEditMode = true;
                $('#hdnIsEdit').val('true');
                $('#hdnTc').val(res.tc);
                $('#Ejmid').val(res.ejmid);
                $('#Ejmdate').val(res.ejmdate || '');
                $('#Epzname').val(res.epzname || '');
                $('#lblCreationDate').text(res.ldateDisplay || '');
                $('#lblModifyDate').text(res.modifyDateDisplay || '');

                entryRows = res.jobNo ? [{
                    jobNo: res.jobNo,
                    quantity: res.quantity || '',
                    weight: res.weight || '',
                    epzcustomHandaling: res.epzcustomHandaling != null ? res.epzcustomHandaling : 0,
                    loadingUnloadingBill: res.loadingUnloadingBill != null ? res.loadingUnloadingBill : 0
                }] : [];

                renderEntryRows();
                if (jobTable) jobTable.ajax.reload(null, false);
            })
            .fail(function (xhr) {
                toastr.error(xhr.responseJSON?.message || 'Failed to load record.');
            });
    });

    function clearForm() {
        isEditMode = false;
        $('#hdnIsEdit').val('false');
        $('#hdnTc').val('');
        entryRows = [];
        renderEntryRows();
        $('#Epzname').val('');
        $('#lblModifyDate').text('');
        $('#chkAllSaved').prop('checked', false);
        syncJobCheckboxes();

        $.get(apiUrl('GetNextId')).done(function (res) {
            $('#Ejmid').val(res.ejmid);
            $('#Ejmdate').val(res.creationDate);
            $('#lblCreationDate').text(res.creationDate);
        });
    }

    $('#EJM-ClearBtn').on('click', function () {
        clearForm();
    });

    $('#EJM-SaveBtn').on('click', function () {
        if (entryRows.length === 0) {
            toastr.warning('Please select at least one Job No from Job Entry Lists.');
            return;
        }

        const payload = {
            Ejmid: isEditMode ? $('#Ejmid').val() : null,
            Ejmdate: $('#Ejmdate').val(),
            Epzname: $('#Epzname').val(),
            Items: entryRows.map(function (r) {
                return {
                    JobNo: r.jobNo,
                    EpzcustomHandaling: parseFloat(r.epzcustomHandaling) || 0,
                    LoadingUnloadingBill: parseFloat(r.loadingUnloadingBill) || 0
                };
            })
        };

        $.ajax({
            url: apiUrl('Save'),
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(payload),
            success: function (res) {
                if (res.success) {
                    toastr.success(res.message);
                    clearForm();
                    if (savedTable) savedTable.ajax.reload(null, false);
                } else {
                    toastr.warning(res.message);
                }
            },
            error: function (xhr) {
                toastr.error(xhr.responseJSON?.message || 'Save failed.');
            }
        });
    });

    $('#EJM-DeleteBtn').on('click', function () {
        const ids = [];
        $('#savedEjmTable .saved-row-chk:checked').each(function () {
            ids.push($(this).val());
        });

        if (ids.length === 0) {
            toastr.warning('Please select at least one record to delete.');
            return;
        }

        const doDelete = function () {
            $.ajax({
                url: apiUrl('Delete'),
                type: 'POST',
                contentType: 'application/json',
                data: JSON.stringify(ids),
                success: function (res) {
                    if (res.success) {
                        toastr.success(res.message);
                        clearForm();
                        if (savedTable) savedTable.ajax.reload(null, false);
                    } else {
                        toastr.warning(res.message);
                    }
                },
                error: function (xhr) {
                    toastr.error(xhr.responseJSON?.message || 'Delete failed.');
                }
            });
        };

        if (typeof Swal !== 'undefined') {
            Swal.fire({
                title: 'Delete selected record(s)?',
                text: `Are you sure you want to delete ${ids.length} record(s)?`,
                icon: 'warning',
                showCancelButton: true,
                confirmButtonColor: '#d33',
                confirmButtonText: 'Yes, delete'
            }).then(function (result) {
                if (result.isConfirmed) {
                    doDelete();
                }
            });
        } else if (confirm(`Delete ${ids.length} selected record(s)?`)) {
            doDelete();
        }
    });
});
