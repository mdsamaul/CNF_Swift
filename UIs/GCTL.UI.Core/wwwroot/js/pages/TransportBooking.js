$(document).ready(function () {
    let tempItems = [];
    let selectedTempTc = 0;

    // #region Helpers: Date & Time
    function formatDmy(date) {
        const d = String(date.getDate()).padStart(2, '0');
        const m = String(date.getMonth() + 1).padStart(2, '0');
        const y = date.getFullYear();
        return `${d}/${m}/${y}`;
    }

    function formatIso(date) {
        const y = date.getFullYear();
        const m = String(date.getMonth() + 1).padStart(2, '0');
        const d = String(date.getDate()).padStart(2, '0');
        return `${y}-${m}-${d}`;
    }

    function formatCurrentTime() {
        const now = new Date();
        let h = now.getHours();
        const m = String(now.getMinutes()).padStart(2, '0');
        const ampm = h >= 12 ? 'PM' : 'AM';
        h = h % 12 || 12;
        return `${String(h).padStart(2, '0')}:${m} ${ampm}`;
    }

    function setPickerDate(selector, val) {
        const $el = $(selector);
        $el.val(val || '');
        if (typeof window.setDate === 'function') {
            window.setDate(selector, val || '');
        }
    }

    function setPickerTime(selector, val) {
        const $el = $(selector);
        $el.val(val || '');
        if (typeof window.setTime === 'function') {
            window.setTime(selector, val || '', false);
        }
    }

    function getPickerTime(selector) {
        const $el = $(selector);
        const inst = $el.data('custom-instance');
        if (inst && inst._fpInstance) {
            const fp = inst._fpInstance;
            if (fp.hourElement && fp.hourElement.value !== '') {
                const h = String(fp.hourElement.value || '12').padStart(2, '0');
                const m = String(fp.minuteElement ? fp.minuteElement.value || '00' : '00').padStart(2, '0');
                const s = String(fp.secondElement ? fp.secondElement.value || '00' : '00').padStart(2, '0');
                const ampm = fp.amPM ? (fp.amPM.textContent || 'AM').trim() : 'AM';
                return `${h}:${m}:${s} ${ampm}`;
            }
            if (fp.selectedDates && fp.selectedDates.length > 0) {
                const d = fp.selectedDates[0];
                let h = d.getHours();
                const m = String(d.getMinutes()).padStart(2, '0');
                const s = String(d.getSeconds()).padStart(2, '0');
                const ampm = h >= 12 ? 'PM' : 'AM';
                h = h % 12 || 12;
                return `${String(h).padStart(2, '0')}:${m}:${s} ${ampm}`;
            }
        }
        return $el.val() || '';
    }

    function setSelectVal(selector, val) {
        const $el = $(selector);
        $el.val(val || '').trigger('change.select2');
    }

    function initDefaultDateTimes() {
        const todayDmy = formatDmy(new Date());
        const nowTime = formatCurrentTime();
        setPickerDate('#bookingDate', todayDmy);
        setPickerTime('#bookingTime', nowTime);
        setPickerDate('#challanDate', todayDmy);
        setPickerTime('#challanTime', nowTime);
    }

    initDefaultDateTimes();
    // #endregion

    // #region Quick Range Filter
    let isApplyingQuickRange = false;

    function getQuickRangeDates(preset) {
        const now = new Date();
        const to = new Date(now.getFullYear(), now.getMonth(), now.getDate());
        let from = null;

        switch (preset) {
            case 'today':
                from = new Date(to);
                break;
            case 'thisMonth':
                from = new Date(to.getFullYear(), to.getMonth(), 1);
                break;
            case 'last7':
                from = new Date(to);
                from.setDate(from.getDate() - 6);
                break;
            case 'last30':
                from = new Date(to);
                from.setDate(from.getDate() - 29);
                break;
            case 'last90':
                from = new Date(to.getFullYear(), to.getMonth() - 2, 1);
                break;
            case 'fytd': {
                const fyYear = to.getMonth() >= 6 ? to.getFullYear() : to.getFullYear() - 1;
                from = new Date(fyYear, 6, 1);
                break;
            }
            case 'lastYear': {
                const yr = to.getFullYear() - 1;
                return { from: `${yr}-01-01`, to: `${yr}-12-31` };
            }
            case 'all':
                return { from: '', to: '' };
            default:
                return null;
        }
        return { from: formatIso(from), to: formatIso(to) };
    }

    $('#jobQuickRangeFilter').on('change', function () {
        const preset = $(this).val();
        if (!preset || preset === 'custom') return;
        const range = getQuickRangeDates(preset);
        if (!range) return;
        isApplyingQuickRange = true;
        try {
            setPickerDate('#jobDateFrom', range.from);
            setPickerDate('#jobDateTo', range.to);
        } finally {
            isApplyingQuickRange = false;
        }
        jobTable.ajax.reload();
    });

    $('#jobDateFrom, #jobDateTo').on('change', function () {
        if (isApplyingQuickRange) return;
        $('#jobQuickRangeFilter').val('custom').trigger('change.select2');
        jobTable.ajax.reload();
    });

    $('#jobCustomerFilter, #jobServiceTypeFilter').on('change', function () {
        jobTable.ajax.reload();
    });

    // Apply default Last 3 Months range before initializing DataTable
    (function initDefaultQuickRange() {
        const range = getQuickRangeDates('last90');
        if (range) {
            isApplyingQuickRange = true;
            try {
                setPickerDate('#jobDateFrom', range.from);
                setPickerDate('#jobDateTo', range.to);
            } finally {
                isApplyingQuickRange = false;
            }
        }
    })();
    // #endregion

    // #region Top Table: Job Entry Lists (Row Click Selects)
    const jobTable = $('#JobEntryListTable').DataTable({
        processing: true,
        serverSide: true,
        searching: true,
        deferRender: true,
        language: {
            search: 'Search:',
            searchPlaceholder: 'Job No / Console...'
        },
        lengthMenu: [5, 10, 25, 50],
        pageLength: 5,
        order: [[2, 'desc']],
        ajax: {
            url: '/TransportBooking/GetJobs',
            type: 'POST',
            data: function (d) {
                d.customerId = $('#jobCustomerFilter').val();
                d.serviceTypeId = $('#jobServiceTypeFilter').val();
                d.dateFrom = $('#jobDateFrom').val();
                d.dateTo = $('#jobDateTo').val();
            }
        },
        columns: [
            {
                data: 'jobNo',
                orderable: false,
                className: 'text-center',
                render: function (data) {
                    return `<input type="checkbox" class="form-check-input job-row-chk" value="${data || ''}" />`;
                }
            },
            { data: 'jobNo' },
            { data: 'deliveryDateTimeFormatted', className: 'text-center' },
            { data: 'consoleNumber' },
            { data: 'customerName' },
            { data: 'serviceTypeName' }
        ]
    });

    $('#JobEntryListTable tbody').on('click', 'tr', function (e) {
        const rowData = jobTable.row(this).data();
        if (!rowData || !rowData.jobNo) return;

        $('#JobEntryListTable tbody tr').removeClass('tb-row-selected');
        $('#JobEntryListTable tbody .job-row-chk').prop('checked', false);

        $(this).addClass('tb-row-selected');
        $(this).find('.job-row-chk').prop('checked', true);

        loadJobDetails(rowData.jobNo);
    });

    function loadJobDetails(jobNo) {
        $.get('/TransportBooking/GetJobDetails', { jobNo }, function (res) {
            if (!res) return;
            $('#jobNo').val(res.jobNo || '');
            $('#jobDate').val(res.jobDateFormatted || '');
            $('#hdnCustomerId').val(res.customerId || '');
            $('#customerName').val(res.customerName || '');
            $('#customerAddress').val(res.customerAddress || '');
            $('#deliveryDateTime').val(res.deliveryDateTimeFormatted || '');
            $('#serviceTypeName').val(res.serviceTypeName || '');
            $('#jobQuantity').val(res.quantity ?? '');
            setSelectVal('#jobUnit1', res.unit1);
            $('#jobWeight').val(res.weight ?? '');
            setSelectVal('#jobUnit2', res.unit2);
            $('#consoleNumber').val(res.consoleNumber || '');
            $('#remarks').val(res.remarks || '');
            $('#hdnOfrno').val(res.ofrno || '');
            $('#hdnDeliveryPlanId').val(res.deliveryPlanId || '');
            $('#numberOfTransport').val(res.numberOfTransport || '');

            // Pre-fill detail defaults from Job
            $('#detailQuantity').val(res.quantity ?? '');
            setSelectVal('#detailUnit1', res.unit1);
            $('#detailWeight').val(res.weight ?? '');
            setSelectVal('#detailUnit2', res.unit2);
            if (res.vehicleTypeId) setSelectVal('#vehicleTypeId', res.vehicleTypeId);
            if (res.placeOfLoadingId) setSelectVal('#fromPlaceId', res.placeOfLoadingId);
            if (res.deliveryLocationCode) setSelectVal('#toLocationCode', res.deliveryLocationCode);
        });
    }
    // #endregion

    // #region Cascading Dropdowns
    function reloadVehicles() {
        const vehicleTypeId = $('#vehicleTypeId').val();
        const vendorId = $('#vendorId').val();
        const ownHire = $('input[name="ownHairTransport"]:checked').val();

        $.get('/TransportBooking/GetVehicles', { vehicleTypeId, vendorId, ownHire }, function (items) {
            const $ddl = $('#vehicleNo');
            const cur = $ddl.val();
            $ddl.empty().append('<option value="">Select Transport No</option>');
            (items || []).forEach(i => {
                $ddl.append(`<option value="${i.id}">${i.name}</option>`);
            });
            if (cur) $ddl.val(cur);
            $ddl.trigger('change.select2');
        });
    }

    $('#vehicleTypeId, input[name="ownHairTransport"]').on('change', reloadVehicles);

    $('#vendorId').on('change', function () {
        const vendorId = $(this).val();
        reloadVehicles();
        $.get('/TransportBooking/GetVendorBranches', { vendorId }, function (items) {
            const $ddl = $('#vendorBranchId');
            $ddl.empty().append('<option value="">Select Branch Address</option>');
            (items || []).forEach(i => {
                $ddl.append(`<option value="${i.id}">${i.name}</option>`);
            });
            $ddl.trigger('change.select2');
        });
    });
    // #endregion

    // #region Temp Details Grid (Add / Edit / Remove / Reset)
    function isEditMode() {
        return $('#hdnIsEdit').val() === 'true';
    }

    function populateDetailForm(item) {
        if (!item) return;
        selectedTempTc = item.tc;
        $('#hdnDetailTc').val(item.tc);
        $('#btnAddDetailText').text('Update Item');
        $('#btnRemoveDetail').prop('disabled', false);

        $('#detailQuantity').val(item.quntity1 ?? '');
        setSelectVal('#detailUnit1', item.unit1);
        $('#detailWeight').val(item.quntity2 ?? '');
        setSelectVal('#detailUnit2', item.unit2);
        setSelectVal('#vehicleTypeId', item.vehicleTypeId);
        $(`input[name="ownHairTransport"][value="${item.ownHairTransport || 'Swift'}"]`).prop('checked', true);
        setSelectVal('#vehicleNo', item.vehicleNo);
        setSelectVal('#vendorId', item.vendorId);
        setSelectVal('#vendorBranchId', item.vendorBranchId);
        $('#driverName').val(item.driverName || '');
        $('#driverPhone').val(item.driverPhone || '');
        $('#transportCost').val(item.transportCost || '');
        $('#miscellaneous').val(item.miscellaneous || '');
        $('#demurrage').val(item.demurrage || '');
        $('#advancedPayment').val(item.advancedPayment || '');
        $('#lpDemuRate').val(item.lpdemuRate || '');
        $('#unlPDemuRate').val(item.unlPdemuRate || '');
        $('#lpStorageRate').val(item.lpstorageRate || '');
        $('#unlPStorageRate').val(item.unlPstorageRate || '');
        $('#overWeight').val(item.overWeight || '');
        setSelectVal('#overWeightUnitTypeId', item.overWeightUnitTypeId);
        $('#owUnitCost').val(item.owunitCost || '');
        setSelectVal('#owUnitCostUnitTypeId', item.owunitCostUnitTypeId);
        $('#demuDays').val(item.days || '');
        $('#challanNo').val(item.challanNo || '');
        setPickerDate('#challanDate', item.challanDate || '');
        setPickerTime('#challanTime', item.challanTime || '');
        $('#challanInfo').val(item.challanInfo || '');
    }

    function refreshTempTable(autoSelectFirst = false) {
        $.get('/TransportBooking/GetTempDetails', { isEdit: isEditMode() }, function (res) {
            tempItems = res.data || [];
            if (autoSelectFirst && tempItems.length > 0) {
                populateDetailForm(tempItems[0]);
            }
            const $tbody = $('#TempDetailsTable tbody');
            $tbody.empty();

            if (!tempItems.length) {
                $tbody.append('<tr><td colspan="9" class="text-center text-muted py-2">No transport vehicles added yet.</td></tr>');
                return;
            }

            tempItems.forEach(item => {
                $tbody.append(`
                    <tr data-tc="${item.tc}" class="${item.tc === selectedTempTc ? 'table-primary' : ''}">
                        <td>${item.vehicleTypeName || ''}</td>
                        <td>${item.ownHairTransport || ''}</td>
                        <td>${item.vehicleNo || ''}</td>
                        <td>${item.vendorName || ''}</td>
                        <td>${item.driverName || ''}</td>
                        <td class="text-end">${Number(item.transportCost || 0).toFixed(2)}</td>
                        <td class="text-end">${Number(item.advancedPayment || 0).toFixed(2)}</td>
                        <td>${item.challanNo || ''}</td>
                        <td class="text-center">
                            <button type="button" class="btn btn-xs btn-outline-primary btn-edit-temp" data-tc="${item.tc}" title="Edit"><i class="fas fa-edit"></i></button>
                            <button type="button" class="btn btn-xs btn-outline-danger btn-del-temp" data-tc="${item.tc}" title="Remove"><i class="fas fa-trash"></i></button>
                        </td>
                    </tr>
                `);
            });
        });
    }

    function collectDetailDto() {
        return {
            tc: Number($('#hdnDetailTc').val() || 0),
            transportBookingId: $('#transportBookingId').val() || '',
            quntity1: $('#detailQuantity').val() ? Number($('#detailQuantity').val()) : null,
            unit1: $('#detailUnit1').val() || '',
            quntity2: $('#detailWeight').val() ? Number($('#detailWeight').val()) : null,
            unit2: $('#detailUnit2').val() || '',
            vehicleTypeId: $('#vehicleTypeId').val() || '',
            ownHairTransport: $('input[name="ownHairTransport"]:checked').val() || 'Swift',
            vehicleNo: $('#vehicleNo').val() || '',
            vendorId: $('#vendorId').val() || '',
            vendorBranchId: $('#vendorBranchId').val() || '',
            driverName: $('#driverName').val() || '',
            driverPhone: $('#driverPhone').val() || '',
            transportCost: Number($('#transportCost').val() || 0),
            miscellaneous: $('#miscellaneous').val() ? Number($('#miscellaneous').val()) : 0,
            demurrage: $('#demurrage').val() ? Number($('#demurrage').val()) : 0,
            advancedPayment: Number($('#advancedPayment').val() || 0),
            lpdemuRate: Number($('#lpDemuRate').val() || 0),
            unlPdemuRate: Number($('#unlPDemuRate').val() || 0),
            lpstorageRate: Number($('#lpStorageRate').val() || 0),
            unlPstorageRate: Number($('#unlPStorageRate').val() || 0),
            overWeight: Number($('#overWeight').val() || 0),
            overWeightUnitTypeId: $('#overWeightUnitTypeId').val() || '',
            owunitCost: Number($('#owUnitCost').val() || 0),
            owunitCostUnitTypeId: $('#owUnitCostUnitTypeId').val() || '',
            days: $('#demuDays').val() || '0',
            challanNo: $('#challanNo').val() || '',
            challanDate: $('#challanDate').val() || '',
            challanTime: getPickerTime('#challanTime'),
            challanInfo: $('#challanInfo').val() || '',
            jobNo: $('#jobNo').val() || '',
            customerId: $('#hdnCustomerId').val() || '',
            ofrno: $('#hdnOfrno').val() || '',
            deliveryPlanId: $('#hdnDeliveryPlanId').val() || '',
            consoleNumber: $('#consoleNumber').val() || ''
        };
    }

    function resetDetailForm() {
        selectedTempTc = 0;
        $('#hdnDetailTc').val('0');
        $('#btnAddDetailText').text('Add to List');
        $('#btnRemoveDetail').prop('disabled', true);

        setSelectVal('#vehicleTypeId', '');
        $('#ownHairTransport_Swift').prop('checked', true);
        setSelectVal('#vehicleNo', '');
        setSelectVal('#vendorId', '');
        setSelectVal('#vendorBranchId', '');
        $('#driverName, #driverPhone, #transportCost, #miscellaneous, #demurrage, #advancedPayment').val('');
        $('#lpDemuRate, #unlPDemuRate, #lpStorageRate, #unlPStorageRate, #overWeight, #owUnitCost, #demuDays').val('');
        setSelectVal('#overWeightUnitTypeId', '');
        setSelectVal('#owUnitCostUnitTypeId', '');
        $('#challanNo, #challanInfo').val('');
        setPickerDate('#challanDate', formatDmy(new Date()));
        setPickerTime('#challanTime', formatCurrentTime());
    }

    $('#btnAddDetail').on('click', function () {
        if (!$('#jobNo').val()) {
            toastr.warning('Please select a Job from Job Entry Lists first.');
            return;
        }
        if (!$('#transportCost').val()) {
            toastr.warning('Transport Cost is required.');
            $('#transportCost').focus();
            return;
        }

        const dto = collectDetailDto();
        const tc = Number($('#hdnDetailTc').val() || 0);
        const url = tc > 0
            ? `/TransportBooking/UpdateTempDetail?tc=${tc}&isEdit=${isEditMode()}`
            : `/TransportBooking/AddTempDetail?isEdit=${isEditMode()}`;

        $.ajax({
            url,
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(dto),
            success: function (res) {
                if (res.success) {
                    toastr.success(res.message);
                    resetDetailForm();
                    refreshTempTable();
                } else {
                    toastr.error(res.message || 'Operation failed.');
                }
            }
        });
    });

    $(document).on('click', '.btn-edit-temp', function () {
        const tc = Number($(this).data('tc'));
        const item = tempItems.find(x => x.tc === tc);
        if (!item) return;
        populateDetailForm(item);
        $('#TempDetailsTable tbody tr').removeClass('table-primary');
        $(this).closest('tr').addClass('table-primary');
    });

    $(document).on('click', '.btn-del-temp', function () {
        const tc = Number($(this).data('tc'));
        $.post(`/TransportBooking/DeleteTempDetail?tc=${tc}&isEdit=${isEditMode()}`, function (res) {
            if (res.success) {
                toastr.success(res.message);
                if (selectedTempTc === tc) resetDetailForm();
                refreshTempTable();
            }
        });
    });

    $('#btnRemoveDetail').on('click', function () {
        if (!selectedTempTc) return;
        $.post(`/TransportBooking/DeleteTempDetail?tc=${selectedTempTc}&isEdit=${isEditMode()}`, function (res) {
            if (res.success) {
                toastr.success(res.message);
                resetDetailForm();
                refreshTempTable();
            }
        });
    });

    $('#btnResetDetail').on('click', resetDetailForm);
    // #endregion

    // #region Bottom Table: Saved Transport Bookings
    const bookingTable = $('#TransportBookingListTable').DataTable({
        processing: true,
        serverSide: true,
        searching: false,
        lengthMenu: [10, 25, 50],
        pageLength: 10,
        order: [[4, 'desc']],
        ajax: {
            url: '/TransportBooking/GetBookings',
            type: 'POST',
            data: function (d) {
                d.searchTerm = $('#bookingSearchInput').val();
            }
        },
        columns: [
            {
                data: 'transportBookingId',
                orderable: false,
                className: 'text-center',
                render: function (data) {
                    return `<input type="checkbox" class="form-check-input booking-chk" value="${data}" />`;
                }
            },
            {
                data: 'transportBookingId',
                render: function (data) {
                    return `<a href="javascript:void(0)" class="fw-bold text-primary booking-edit-link" data-id="${data}">${data}</a>`;
                }
            },
            { data: 'jobNo' },
            { data: 'consoleNumber' },
            { data: 'bookingDateTimeFormatted', className: 'text-center' },
            { data: 'transArriDtFormatted', className: 'text-center' },
            { data: 'depDtFormatted', className: 'text-center' },
            { data: 'delUnloadingDtFormatted', className: 'text-center' },
            { data: 'vehicleCount', className: 'text-center' },
            {
                data: 'totalCost',
                className: 'text-end',
                render: function (data) {
                    return Number(data || 0).toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
                }
            }
        ]
    });

    let bookingSearchTimer = null;
    $('#bookingSearchInput').on('keyup', function () {
        clearTimeout(bookingSearchTimer);
        bookingSearchTimer = setTimeout(() => bookingTable.ajax.reload(), 350);
    });

    $('#chkAllBookings').on('change', function () {
        $('.booking-chk').prop('checked', $(this).is(':checked'));
    });

    $(document).on('click', '.booking-edit-link', function () {
        const bookingId = $(this).data('id');
        $.get('/TransportBooking/GetBookingById', { bookingId }, function (res) {
            if (!res) return;
            $('#hdnIsEdit').val('true');
            $('#transportBookingId').val(res.transportBookingId);
            setPickerDate('#bookingDate', res.bookingDate);
            setPickerTime('#bookingTime', res.bookingTime);
            $('#hdnCustomerId').val(res.customerId);
            $('#hdnOfrno').val(res.ofrno);
            $('#hdnDeliveryPlanId').val(res.deliveryPlanId);
            $('#consoleNumber').val(res.consoleNumber);
            $('#remarks').val(res.remarks);

            setPickerDate('#transArriDate', res.transArriDate);
            setPickerTime('#transArriTime', res.transArriTime);
            setPickerDate('#loadingDate', res.loadingDate);
            setPickerTime('#loadingTime', res.loadingTime);
            setPickerDate('#depDate', res.depDate);
            setPickerTime('#depTime', res.depTime);
            setPickerDate('#delPointArriDate', res.delPointArriDate);
            setPickerTime('#delPointArriTime', res.delPointArriTime);
            setPickerDate('#delUnloadingDate', res.delUnloadingDate);
            setPickerTime('#delUnloadingTime', res.delUnloadingTime);
            setPickerDate('#delDepDate', res.delDepDate);
            setPickerTime('#delDepTime', res.delDepTime);

            $('#creationDateDisplay').text(res.creationDateFormatted || '-');
            $('#lastUpdateDateDisplay').text(res.lastUpdateDateFormatted || '-');

            if (res.jobInfo) {
                $('#jobNo').val(res.jobInfo.jobNo || '');
                $('#jobDate').val(res.jobInfo.jobDateFormatted || '');
                $('#customerName').val(res.jobInfo.customerName || '');
                $('#customerAddress').val(res.jobInfo.customerAddress || '');
                $('#deliveryDateTime').val(res.jobInfo.deliveryDateTimeFormatted || '');
                $('#serviceTypeName').val(res.jobInfo.serviceTypeName || '');
                $('#jobQuantity').val(res.jobInfo.quantity ?? '');
                setSelectVal('#jobUnit1', res.jobInfo.unit1);
                $('#jobWeight').val(res.jobInfo.weight ?? '');
                setSelectVal('#jobUnit2', res.jobInfo.unit2);
                $('#numberOfTransport').val(res.jobInfo.numberOfTransport || '');
                if (res.jobInfo.placeOfLoadingId) setSelectVal('#fromPlaceId', res.jobInfo.placeOfLoadingId);
                if (res.jobInfo.deliveryLocationCode) setSelectVal('#toLocationCode', res.jobInfo.deliveryLocationCode);
            }

            refreshTempTable(true);
            window.scrollTo({ top: 300, behavior: 'smooth' });
        });
    });
    // #endregion

    // #region Save, Clear, Delete, Dashboard Refresh
    function refreshDashboard() {
        $.get('/TransportBooking/GetDashboardStats', function (d) {
            if (!d) return;
            $('#kpiTodayBookings').text(d.todayBookings);
            $('#kpiTotalBookings').text(d.totalBookings);
            $('#kpiPendingJobs').text(d.pendingJobs);
            $('#kpiTodayCost').text(Number(d.todayTransportCost || 0).toLocaleString());
            $('#kpiTotalCost').text(Number(d.totalTransportCost || 0).toLocaleString());
            $('#kpiSwiftHire').text(`${d.swiftCount} / ${d.hireCount}`);
        });
    }

    function resetAllForm() {
        $('#hdnIsEdit').val('false');
        $('#transportBookingForm')[0].reset();
        $('#hdnCustomerId, #hdnOfrno, #hdnDeliveryPlanId').val('');
        $('#JobEntryListTable tbody tr').removeClass('tb-row-selected');
        $('#JobEntryListTable tbody .job-row-chk').prop('checked', false);

        ['#transArriDate', '#loadingDate', '#depDate', '#delPointArriDate', '#delUnloadingDate', '#delDepDate'].forEach(s => setPickerDate(s, ''));
        ['#transArriTime', '#loadingTime', '#depTime', '#delPointArriTime', '#delUnloadingTime', '#delDepTime'].forEach(s => setPickerTime(s, ''));

        setSelectVal('#jobUnit1', '');
        setSelectVal('#jobUnit2', '');
        setSelectVal('#detailUnit1', '');
        setSelectVal('#detailUnit2', '');
        setSelectVal('#fromPlaceId', '');
        setSelectVal('#toLocationCode', '');
        resetDetailForm();
        initDefaultDateTimes();

        $('#creationDateDisplay').text(formatDmy(new Date()));
        $('#lastUpdateDateDisplay').text('-');

        $.get('/TransportBooking/GetNextBookingNo', function (res) {
            $('#transportBookingId').val(res.bookingNo);
        });
        $.post('/TransportBooking/ClearTempDetails?isEdit=false', refreshTempTable);
    }

    $('.saveBtn').on('click', function () {
        if (!$('#jobNo').val()) {
            toastr.warning('Please select a Job from Job Entry Lists.');
            return;
        }
        if (!$('#bookingDate').val()) {
            toastr.warning('Booking Date is required.');
            return;
        }

        const req = {
            transportBookingId: $('#transportBookingId').val(),
            bookingDate: $('#bookingDate').val(),
            bookingTime: getPickerTime('#bookingTime'),
            jobNo: $('#jobNo').val(),
            customerId: $('#hdnCustomerId').val(),
            ofrno: $('#hdnOfrno').val(),
            deliveryPlanId: $('#hdnDeliveryPlanId').val(),
            consoleNumber: $('#consoleNumber').val(),
            remarks: $('#remarks').val(),
            transArriDate: $('#transArriDate').val(),
            transArriTime: getPickerTime('#transArriTime'),
            loadingDate: $('#loadingDate').val(),
            loadingTime: getPickerTime('#loadingTime'),
            depDate: $('#depDate').val(),
            depTime: getPickerTime('#depTime'),
            delPointArriDate: $('#delPointArriDate').val(),
            delPointArriTime: getPickerTime('#delPointArriTime'),
            delUnloadingDate: $('#delUnloadingDate').val(),
            delUnloadingTime: getPickerTime('#delUnloadingTime'),
            delDepDate: $('#delDepDate').val(),
            delDepTime: getPickerTime('#delDepTime'),
            isEdit: isEditMode()
        };

        $.ajax({
            url: '/TransportBooking/SaveBooking',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(req),
            success: function (res) {
                if (res.success) {
                    toastr.success(res.message);
                    resetAllForm();
                    bookingTable.ajax.reload();
                    jobTable.ajax.reload();
                    refreshDashboard();
                } else {
                    toastr.error(res.message || 'Save failed.');
                }
            },
            error: function () {
                toastr.error('An error occurred while saving.');
            }
        });
    });

    $('#clearBtn').on('click', function () {
        resetAllForm();
    });

    $('#deleteBtn').on('click', function () {
        const ids = $('.booking-chk:checked').map(function () { return $(this).val(); }).get();
        if (!ids.length) {
            toastr.warning('Please select at least one booking to delete.');
            return;
        }
        if (!confirm(`Delete ${ids.length} selected booking(s)?`)) return;

        $.ajax({
            url: '/TransportBooking/DeleteBookings',
            type: 'POST',
            contentType: 'application/json',
            data: JSON.stringify(ids),
            success: function (res) {
                if (res.success) {
                    toastr.success(res.message);
                    bookingTable.ajax.reload();
                    jobTable.ajax.reload();
                    refreshDashboard();
                } else {
                    toastr.error(res.message || 'Delete failed.');
                }
            }
        });
    });
    // #endregion
});
