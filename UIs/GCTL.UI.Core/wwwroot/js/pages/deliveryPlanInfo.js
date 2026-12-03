(function ($) {
    'use strict';

    window.gctlRenderers = window.gctlRenderers || {};
    window.gctlRenderers.formatDate = function (data) {
        if (!data) return '';
        var d = new Date(data);
        if (isNaN(d.getTime())) return data;
        var day = String(d.getDate()).padStart(2, '0');
        var month = String(d.getMonth() + 1).padStart(2, '0');
        var year = d.getFullYear();
        return day + '/' + month + '/' + year;
    };

    function cleanNullText(val) {
        if (val === null || val === undefined) return '';
        var s = String(val).trim();
        var u = s.toUpperCase();
        if (u === 'NULL' || u === 'NILL' || u === 'NIL') return '';
        return s;
    }

    window.gctlRenderers.cleanNullText = function (data) {
        return cleanNullText(data);
    };

    var jobTable = null;
    var planTable = null;
    var deliveryDatePicker = null;
    var deliveryTimePicker = null;
    var selectedJobs = [];
    var filterDebounce = null;
    var isProgrammaticDate = false;
    var isSilentRange = false;
    var pendingDeleteIds = [];

    function notify(type, message) {
        if (window.toastr && typeof window.toastr[type] === 'function') {
            window.toastr[type](message);
        } else {
            alert(message);
        }
    }

    function formatDateDmy(d) {
        var day = String(d.getDate()).padStart(2, '0');
        var month = String(d.getMonth() + 1).padStart(2, '0');
        var year = d.getFullYear();
        return day + '/' + month + '/' + year;
    }

    function formatTime12(d) {
        var h = d.getHours();
        var ampm = h >= 12 ? 'PM' : 'AM';
        var h12 = h % 12;
        if (h12 === 0) h12 = 12;
        var hh = String(h12).padStart(2, '0');
        var mm = String(d.getMinutes()).padStart(2, '0');
        var ss = String(d.getSeconds()).padStart(2, '0');
        return hh + ':' + mm + ':' + ss + ' ' + ampm;
    }

    function formatDateTime12(d) {
        return formatDateDmy(d) + ' ' + formatTime12(d);
    }

    function getFilterVal(selector) {
        var $el = $(selector);
        if (!$el.length) return '';
        var inst = $el.data('customDdInstance');
        if (inst && typeof inst.getValue === 'function') {
            var v = inst.getValue();
            if (Array.isArray(v)) return v.filter(Boolean).join(',');
            return v ? String(v).trim() : '';
        }
        var raw = $el.val();
        if (Array.isArray(raw)) return raw.filter(Boolean).join(',');
        return raw ? String(raw).trim() : '';
    }

    function getDateVal(id) {
        var $el = $('#' + id);
        if (!$el.length) return '';
        var fp = $el.data('customFpInstance') || ($el[0] ? $el[0]._flatpickr : null);
        if (fp) {
            if (fp.selectedDates && fp.selectedDates.length) {
                return formatDateDmy(fp.selectedDates[0]);
            }
            if (fp.altInput && fp.altInput.value) {
                return fp.altInput.value.trim();
            }
        }
        return ($el.val() || '').trim();
    }

    function setFilterDate(id, dateObj) {
        var el = document.getElementById(id);
        if (!el || !dateObj) return;
        var dmy = formatDateDmy(dateObj);
        isProgrammaticDate = true;
        try {
            var $el = $(el);
            var fp = $el.data('customFpInstance') || el._flatpickr;
            if (fp && typeof fp.setDate === 'function') {
                fp.setDate(dateObj, false);
                if (fp.altInput) fp.altInput.value = dmy;
            }
            $el.val(dmy);
        } finally {
            setTimeout(function () { isProgrammaticDate = false; }, 0);
        }
    }

    function setQuickRangeSilent(val) {
        var $el = $('#dpQuickRange');
        if (!$el.length) return;
        isSilentRange = true;
        try {
            $el.val(val);
            var label = $el.find('option[value="' + val + '"]').text() || '';
            var inst = $el.data('customDdInstance');
            if (inst && typeof inst.setValue === 'function') {
                inst.setValue(val, label);
            } else if (typeof window.setCustomDropdownValue === 'function') {
                window.setCustomDropdownValue('dpQuickRange', val);
            }
        } finally {
            setTimeout(function () { isSilentRange = false; }, 0);
        }
    }

    function applyQuickRange(code) {
        if (!code || code === 'custom') return;
        var today = new Date();
        var from = new Date(today.getFullYear(), today.getMonth(), today.getDate());
        var to = new Date(today.getFullYear(), today.getMonth(), today.getDate());

        switch (code) {
            case 'today': break;
            case '7d': from.setDate(today.getDate() - 7); break;
            case '30d': from.setDate(today.getDate() - 30); break;
            case 'this_month': from = new Date(today.getFullYear(), today.getMonth(), 1); break;
            case '3m': from.setMonth(today.getMonth() - 3); break;
            case 'this_year': from = new Date(today.getFullYear(), 0, 1); break;
            default: return;
        }

        setFilterDate('dpDateFrom', from);
        setFilterDate('dpDateTo', to);
        reloadJobGrid();
    }

    function loadDropdown(url, selector, placeholder) {
        $.ajax({
            url: url,
            type: 'GET',
            success: function (response) {
                var $sel = $(selector);
                var isMulti = $sel.prop('multiple') || $sel.hasClass('custom-select-multi');
                $sel.empty();
                if (!isMulti && placeholder) {
                    $sel.append($('<option></option>').val('').text(placeholder));
                }

                var list = Array.isArray(response) ? response : (response && Array.isArray(response.data) ? response.data : []);
                list.forEach(function (item) {
                    if (item === null || item === undefined) return;
                    var val = item.value ?? item.Value ?? item.code ?? item.Code ?? item.id ?? item.Id ?? '';
                    var txt = item.text ?? item.Text ?? item.name ?? item.Name ?? val;
                    if (val !== '' || !isMulti) {
                        $sel.append($('<option></option>').val(val).text(txt));
                    }
                });

                var id = $sel.attr('id');
                if (id && typeof window.reinitCustomDropdownById === 'function') {
                    window.reinitCustomDropdownById(id);
                }
            }
        });
    }

    function initDeliveryDateTimePicker() {
        var now = new Date();
        var $dateInput = $('#dpDeliveryDate');
        var $timeInput = $('#dpDeliveryTime');

        if (typeof flatpickr !== 'undefined') {
            if ($dateInput.length) {
                deliveryDatePicker = flatpickr('#dpDeliveryDate', {
                    dateFormat: 'd/m/Y',
                    allowInput: true,
                    defaultDate: now
                });
            }
            if ($timeInput.length) {
                deliveryTimePicker = flatpickr('#dpDeliveryTime', {
                    enableTime: true,
                    noCalendar: true,
                    inline: true,
                    enableSeconds: true,
                    dateFormat: 'h:i:S K',
                    allowInput: true,
                    defaultDate: now
                });
            }
        } else {
            $dateInput.val(formatDateDmy(now));
            $timeInput.val(formatTime12(now));
        }
    }

    function setDeliveryDateTimeValue(valStr) {
        var $dateInput = $('#dpDeliveryDate');
        var $timeInput = $('#dpDeliveryTime');

        if (!valStr) {
            var now = new Date();
            if (deliveryDatePicker) deliveryDatePicker.setDate(now, false);
            $dateInput.val(formatDateDmy(now));
            if (deliveryTimePicker) deliveryTimePicker.setDate(now, false);
            $timeInput.val(formatTime12(now));
            return;
        }

        var trimmed = String(valStr).trim();
        var spaceIdx = trimmed.indexOf(' ');
        var datePart = spaceIdx > -1 ? trimmed.substring(0, spaceIdx).trim() : trimmed;
        var timePart = spaceIdx > -1 ? trimmed.substring(spaceIdx + 1).trim() : formatTime12(new Date());

        if (deliveryDatePicker) {
            deliveryDatePicker.setDate(datePart, false, 'd/m/Y');
        }
        $dateInput.val(datePart);

        if (deliveryTimePicker) {
            deliveryTimePicker.setDate(timePart, false, 'h:i:S K');
        }
        $timeInput.val(timePart);
    }

    function getDeliveryDateTimeValue() {
        var datePart = ($('#dpDeliveryDate').val() || '').trim();
        var timePart = ($('#dpDeliveryTime').val() || '').trim();
        if (!datePart) return '';
        return timePart ? (datePart + ' ' + timePart) : datePart;
    }

    function initGrids() {
        if (!$.gctlGrid || typeof $.gctlGrid.initFromModel !== 'function') return;

        jobTable = $.gctlGrid.initFromModel({
            gridId: 'dpJobTable',
            ajaxData: function (d) {
                d.customerid = getFilterVal('#dpCustomer');
                d.shipmentmodeid = getFilterVal('#dpShipmentMode');
                d.dateFrom = getDateVal('dpDateFrom');
                d.dateTo = getDateVal('dpDateTo');
                d.branch = getFilterVal('#dpBranch');
                d.port = getFilterVal('#dpPort');
                d.jobStatus = getFilterVal('#dpJobStatus');
            }
        });

        planTable = $.gctlGrid.initFromModel({
            gridId: 'dpPlanTable'
        });

        // Restore checked checkboxes on job table page redraw
        $('#dpJobTable').on('draw.dt', function () {
            var allVisibleChecked = true;
            var $boxes = $('#dpJobTable tbody .dp-job-checkbox');
            if ($boxes.length === 0) {
                allVisibleChecked = false;
            } else {
                $boxes.each(function () {
                    var val = String($(this).val() || '').trim();
                    var checked = selectedJobs.indexOf(val) !== -1;
                    $(this).prop('checked', checked);
                    if (!checked) allVisibleChecked = false;
                });
            }
            $('#dpJobSelectAll').prop('checked', allVisibleChecked);
        });

        $('#dpPlanTable').on('draw.dt', function () {
            $('#dpPlanSelectAll').prop('checked', false);
        });
    }

    function reloadJobGrid() {
        clearTimeout(filterDebounce);
        filterDebounce = setTimeout(function () {
            if ($.gctlGrid && typeof $.gctlGrid.reload === 'function') {
                $.gctlGrid.reload('dpJobTable', true);
            } else if (jobTable && jobTable.ajax) {
                jobTable.ajax.reload(null, true);
            }
        }, 120);
    }

    function reloadPlanGrid() {
        if ($.gctlGrid && typeof $.gctlGrid.reload === 'function') {
            $.gctlGrid.reload('dpPlanTable', true);
        } else if (planTable && planTable.ajax) {
            planTable.ajax.reload(null, true);
        }
    }

    function populateJobHeader(h) {
        if (!h) {
            clearJobHeaderFields();
            return;
        }
        $('#dpJobNo').val(h.jobNo || '');
        if (parseFloat($('#dpTc').val() || '0') <= 0) {
            $('#dpConsoleNumber').val(cleanNullText(h.consoleNo));
        }
        $('#dpShipmentModeDisplay').val(h.shipmentMode || '');
        $('#dpCustomerName').val(h.customerName || '');
        $('#dpCustomerAddress').val(h.customerAddress || '');
        $('#dpLcValue').val(cleanNullText(h.lcValue));
        $('#dpInvoiceNo').val(cleanNullText(h.invoiceNo));
        $('#dpMaterialDescription').val(cleanNullText(h.materialDescription));
        $('#dpQty').val(cleanNullText(h.qty));
        $('#dpWeight').val(cleanNullText(h.weight));
        $('#dpEtaDate').val(cleanNullText(h.etaDate));
        $('#dpAtaDate').val(cleanNullText(h.ataDate));
        $('#dpEtbDate').val(cleanNullText(h.etbDate));
        $('#dpAtbDate').val(cleanNullText(h.atbDate));
        $('#dpUnStuffingDate').val(cleanNullText(h.unStuffingDate));
        $('#dpDateOfClearance').val(cleanNullText(h.dateOfClearance));
        $('#dpJobRemarks').val(cleanNullText(h.jobRemarks));
    }

    function clearJobHeaderFields() {
        $('#dpJobNo, #dpShipmentModeDisplay, #dpCustomerName, #dpCustomerAddress, #dpLcValue, #dpInvoiceNo, #dpMaterialDescription, #dpQty, #dpWeight, #dpEtaDate, #dpAtaDate, #dpEtbDate, #dpAtbDate, #dpUnStuffingDate, #dpDateOfClearance, #dpJobRemarks').val('');
    }

    function loadJobHeader(jobNo) {
        if (!jobNo) {
            clearJobHeaderFields();
            return;
        }
        $.get('/DeliveryPlanInfo/GetJobHeader', { jobNo: jobNo }, function (data) {
            populateJobHeader(data);
        });
    }

    function fetchNextDeliveryPlanId() {
        $.get('/DeliveryPlanInfo/GetNextDeliveryPlanId', function (res) {
            if (res && res.deliveryPlanId) {
                $('#dpDeliveryPlanId').val(res.deliveryPlanId);
            }
        });
    }

    function clearForm() {
        selectedJobs = [];
        $('#dpTc').val('0');
        $('#dpConsoleNumber').val('');
        clearJobHeaderFields();
        $('#dpJobList').val('');
        $('#dpDeliveryRemarks').val('');
        setDeliveryDateTimeValue(null);
        $('#dpCreationDate').text(formatDateDmy(new Date()));
        $('#dpLastUpdateDate').text('-');

        $('#dpJobSelectAll').prop('checked', false);
        $('#dpJobTable tbody .dp-job-checkbox').prop('checked', false);
        $('#dpPlanSelectAll').prop('checked', false);
        $('#dpPlanTable tbody .dp-plan-checkbox').prop('checked', false);

        fetchNextDeliveryPlanId();
    }

    function syncSelectedJobList(latestJobNo) {
        // Switching from Edit mode to Create mode when user picks pending job(s)
        if (parseFloat($('#dpTc').val() || '0') > 0 && selectedJobs.length > 0) {
            $('#dpTc').val('0');
            $('#dpConsoleNumber').val('');
            $('#dpDeliveryRemarks').val('');
            setDeliveryDateTimeValue(null);
            $('#dpCreationDate').text(formatDateDmy(new Date()));
            $('#dpLastUpdateDate').text('-');
            fetchNextDeliveryPlanId();
        }

        $('#dpJobList').val(selectedJobs.join(', '));
        var jobToShow = latestJobNo || (selectedJobs.length > 0 ? selectedJobs[selectedJobs.length - 1] : '');
        loadJobHeader(jobToShow);
    }

    function saveDeliveryPlan() {
        var tc = parseFloat($('#dpTc').val() || '0');
        var deliveryPlanId = ($('#dpDeliveryPlanId').val() || '').trim();
        var deliveryDateTime = getDeliveryDateTimeValue();
        var remarks = ($('#dpDeliveryRemarks').val() || '').trim();
        var jobNo = ($('#dpJobNo').val() || '').trim();
        var consoleNumber = ($('#dpConsoleNumber').val() || '').trim();

        if (!($('#dpDeliveryDate').val() || '').trim()) {
            notify('warning', 'Please enter Delivery Date.');
            $('#dpDeliveryDate').focus();
            return;
        }
        if (!($('#dpDeliveryTime').val() || '').trim()) {
            notify('warning', 'Please enter Delivery Time.');
            $('#dpDeliveryTime').focus();
            return;
        }

        if (tc <= 0 && selectedJobs.length === 0 && !jobNo) {
            notify('warning', 'Please select at least one Job from the Job Entry List.');
            return;
        }

        var payload = {
            tc: tc,
            deliveryPlanId: deliveryPlanId,
            jobNo: jobNo,
            jobNos: selectedJobs.length > 0 ? selectedJobs : (jobNo ? [jobNo] : []),
            consoleNumber: consoleNumber,
            deliveryDateTime: deliveryDateTime,
            remarks: remarks
        };

        var $btn = $('#DP-SaveBtn, #DP-FormSaveBtn');
        $btn.prop('disabled', true);

        $.ajax({
            url: '/DeliveryPlanInfo/Save',
            type: 'POST',
            contentType: 'application/json; charset=utf-8',
            data: JSON.stringify(payload),
            success: function (res) {
                if (res && res.success) {
                    notify('success', res.message || 'Saved successfully.');
                    clearForm();
                    reloadJobGrid();
                    reloadPlanGrid();
                } else {
                    notify('error', (res && res.message) || 'Failed to save Delivery Plan.');
                }
            },
            error: function (xhr) {
                var msg = (xhr.responseJSON && xhr.responseJSON.message) || 'An error occurred while saving.';
                notify('error', msg);
            },
            complete: function () {
                $btn.prop('disabled', false);
            }
        });
    }

    function loadForEdit(deliveryPlanId) {
        if (!deliveryPlanId) return;
        $.get('/DeliveryPlanInfo/GetById', { deliveryPlanId: deliveryPlanId }, function (data) {
            if (!data) {
                notify('error', 'Delivery Plan not found.');
                return;
            }

            selectedJobs = [];
            $('#dpJobSelectAll').prop('checked', false);
            $('#dpJobTable tbody .dp-job-checkbox').prop('checked', false);

            $('#dpTc').val(data.tc || 0);
            $('#dpDeliveryPlanId').val(data.deliveryPlanId || '');
            $('#dpConsoleNumber').val(data.consoleNumber || '');
            $('#dpDeliveryRemarks').val(data.remarks || '');
            setDeliveryDateTimeValue(data.deliveryDateTime || '');
            $('#dpCreationDate').text(data.creationDateText || '-');
            $('#dpLastUpdateDate').text(data.lastUpdateDateText || '-');

            if (data.jobHeader) {
                populateJobHeader(data.jobHeader);
            } else {
                clearJobHeaderFields();
                $('#dpJobNo').val(data.jobNo || '');
            }

            $('#dpJobList').val(data.jobNo || '');

            var formEl = document.getElementById('dpForm');
            if (formEl) {
                formEl.scrollIntoView({ behavior: 'smooth', block: 'center' });
            }
        }).fail(function () {
            notify('error', 'Failed to load Delivery Plan details.');
        });
    }

    function openDeleteConfirmation() {
        var ids = [];
        $('#dpPlanTable tbody .dp-plan-checkbox:checked').each(function () {
            var val = String($(this).val() || '').trim();
            if (val) ids.push(val);
        });

        // Fallback to currently editing record if no checkbox is selected
        if (ids.length === 0 && parseFloat($('#dpTc').val() || '0') > 0) {
            var currentId = ($('#dpDeliveryPlanId').val() || '').trim();
            if (currentId) ids.push(currentId);
        }

        if (ids.length === 0) {
            notify('warning', 'Please select at least one Delivery Plan record to delete.');
            return;
        }

        pendingDeleteIds = ids;
        $('#deleteModal .title').text('Are you sure you want to delete ' + ids.length + ' Delivery Plan record(s)? This process cannot be undone.');

        var modalEl = document.getElementById('deleteModal');
        if (modalEl && typeof bootstrap !== 'undefined') {
            bootstrap.Modal.getOrCreateInstance(modalEl).show();
        } else if (confirm('Are you sure you want to delete selected Delivery Plan record(s)?')) {
            confirmDelete();
        }
    }

    function confirmDelete() {
        if (!pendingDeleteIds || pendingDeleteIds.length === 0) return;

        $.ajax({
            url: '/DeliveryPlanInfo/Delete',
            type: 'POST',
            contentType: 'application/json; charset=utf-8',
            data: JSON.stringify(pendingDeleteIds),
            success: function (res) {
                var modalEl = document.getElementById('deleteModal');
                if (modalEl && typeof bootstrap !== 'undefined') {
                    var inst = bootstrap.Modal.getInstance(modalEl);
                    if (inst) inst.hide();
                }

                if (res && res.success) {
                    notify('success', res.message || 'Deleted successfully.');
                    clearForm();
                    reloadJobGrid();
                    reloadPlanGrid();
                } else {
                    notify('error', (res && res.message) || 'Delete failed.');
                }
            },
            error: function (xhr) {
                var msg = (xhr.responseJSON && xhr.responseJSON.message) || 'An error occurred while deleting.';
                notify('error', msg);
            },
            complete: function () {
                pendingDeleteIds = [];
            }
        });
    }

    function bindEvents() {
        // Filter Bar events
        $('#dpQuickRange').on('change', function () {
            if (isSilentRange) return;
            var val = $(this).val();
            if (val && val !== 'custom') {
                applyQuickRange(val);
            }
        });

        $(document).on('change', '#dpDateFrom, #dpDateTo', function () {
            if (isProgrammaticDate) return;
            setQuickRangeSilent('custom');
            reloadJobGrid();
        });

        $('#dpBranch, #dpShipmentMode, #dpPort, #dpCustomer, #dpJobStatus').on('change', function () {
            reloadJobGrid();
        });

        // Bind Flatpickr onChange on date filter inputs once initialized
        setTimeout(function () {
            ['dpDateFrom', 'dpDateTo'].forEach(function (id) {
                var el = document.getElementById(id);
                var fp = (el && el._flatpickr) || $('#' + id).data('customFpInstance');
                if (fp && fp.config && Array.isArray(fp.config.onChange)) {
                    fp.config.onChange.push(function () {
                        if (isProgrammaticDate) return;
                        setQuickRangeSilent('custom');
                        reloadJobGrid();
                    });
                }
            });
        }, 400);

        // Top Job Grid checkbox selection
        $(document).on('change', '#dpJobTable tbody .dp-job-checkbox', function () {
            var jobNo = String($(this).val() || '').trim();
            if (!jobNo) return;

            if ($(this).is(':checked')) {
                if (selectedJobs.indexOf(jobNo) === -1) {
                    selectedJobs.push(jobNo);
                }
                syncSelectedJobList(jobNo);
            } else {
                selectedJobs = selectedJobs.filter(function (j) { return j !== jobNo; });
                $('#dpJobSelectAll').prop('checked', false);
                syncSelectedJobList('');
            }
        });

        $(document).on('change', '#dpJobSelectAll', function () {
            var checked = $(this).is(':checked');
            var lastJob = '';
            $('#dpJobTable tbody .dp-job-checkbox').each(function () {
                var jobNo = String($(this).val() || '').trim();
                $(this).prop('checked', checked);
                if (!jobNo) return;
                if (checked) {
                    if (selectedJobs.indexOf(jobNo) === -1) selectedJobs.push(jobNo);
                    lastJob = jobNo;
                } else {
                    selectedJobs = selectedJobs.filter(function (j) { return j !== jobNo; });
                }
            });
            syncSelectedJobList(lastJob);
        });

        // Bottom Plan Grid Edit Link
        $(document).on('click', '#dpPlanTable .dp-edit-link', function (e) {
            e.preventDefault();
            var $tr = $(this).closest('tr');
            var planId = $tr.find('.dp-plan-checkbox').val() || $(this).data('id') || $(this).text().trim();
            loadForEdit(planId);
        });

        // Bottom Plan Grid Select All
        $(document).on('change', '#dpPlanSelectAll', function () {
            var checked = $(this).is(':checked');
            $('#dpPlanTable tbody .dp-plan-checkbox').prop('checked', checked);
        });

        // Toolbar & Form Save Buttons
        $('#DP-SaveBtn, #DP-FormSaveBtn').on('click', function (e) {
            e.preventDefault();
            saveDeliveryPlan();
        });

        $('#DP-DeleteBtn').on('click', function (e) {
            e.preventDefault();
            openDeleteConfirmation();
        });

        $('#DP-ClearBtn').on('click', function (e) {
            e.preventDefault();
            clearForm();
        });

        // Delete Modal Confirm
        $('#deleteModal .js-delete').off('click.dpDelete').on('click.dpDelete', function () {
            confirmDelete();
        });
    }

    $(document).ready(function () {
        if ($.fn.dataTable && $.fn.dataTable.ext) {
            $.fn.dataTable.ext.errMode = 'none';
        }

        loadDropdown('/DeliveryPlanInfo/GetBranchDD', '#dpBranch', 'All Branches');
        loadDropdown('/DeliveryPlanInfo/GetShipmentModeDD', '#dpShipmentMode');
        loadDropdown('/DeliveryPlanInfo/GetPortDD', '#dpPort');
        loadDropdown('/DeliveryPlanInfo/GetCustomerDD', '#dpCustomer');

        initDeliveryDateTimePicker();
        initGrids();
        bindEvents();
    });

})(jQuery);
