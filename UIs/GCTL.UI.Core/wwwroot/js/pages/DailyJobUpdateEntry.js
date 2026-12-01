$(document).ready(function () {

    //#region Select 2

    const initializeSelect = () => {
        $(".create-modify-dateshow").addClass('d-none').removeClass('d-flex');
    };

    initializeSelect();

    //#endregion

    //#region Populate TopTable

    const formatIsoDate = (date) => {
        const y = date.getFullYear();
        const m = String(date.getMonth() + 1).padStart(2, '0');
        const d = String(date.getDate()).padStart(2, '0');
        return `${y}-${m}-${d}`;
    };

    function getQuickRangeDates(preset) {
        const now = new Date();
        const to = new Date(now.getFullYear(), now.getMonth(), now.getDate());
        let from = null;

        switch (preset) {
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
                const fyStartYear = to.getMonth() >= 6 ? to.getFullYear() : to.getFullYear() - 1;
                from = new Date(fyStartYear, 6, 1);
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
        return { from: formatIsoDate(from), to: formatIsoDate(to) };
    }

    let isApplyingQuickRange = false;

    function setFilterDatePair(fromVal, toVal) {
        ['#dateFrom', '#dateFromSm'].forEach(sel => {
            $(sel).val(fromVal);
            if (typeof setDate === 'function') setDate(sel, fromVal);
        });
        ['#dateTo', '#dateToSm'].forEach(sel => {
            $(sel).val(toVal);
            if (typeof setDate === 'function') setDate(sel, toVal);
        });
    }

    function setQuickRangeDropdowns(preset) {
        ['quickRangeFilter', 'quickRangeFilterSm'].forEach(id => {
            const el = document.getElementById(id);
            if (!el) return;
            el.value = preset;
            const opt = Array.from(el.options).find(o => o.value === preset);
            const label = opt ? opt.textContent.trim() : '';
            if (typeof window.setCustomDropdownValue === 'function') {
                window.setCustomDropdownValue(id, preset, label);
            }
        });
    }

    function applyQuickRange(preset, reload = true) {
        if (!preset || preset === 'custom') return;
        const range = getQuickRangeDates(preset);
        if (!range) return;
        isApplyingQuickRange = true;
        try {
            setFilterDatePair(range.from, range.to);
            setQuickRangeDropdowns(preset);
        } finally {
            isApplyingQuickRange = false;
        }
        if (reload && topGrid && topGrid.ajax) {
            topGrid.ajax.reload();
        }
    }

    function getFilters(isBottomGrid = false) {
        if (isBottomGrid) {
            return {
                customerCode: $('#customerLoadGridFilter').val(),
                fromDate: $('#dateLoadGridFrom').val(),
                toDate: $('#dateLoadGridTo').val(),
                searchTerm: $('#statusSearchInput').val()
            };
        }

        const customerVal = $('#customerFilter').val() || $('#customerFilterSm').val();
        const shipmentVal = $('#shipmentModeFilter').val() || $('#shipmentModeFilterSm').val();
        const dateFromVal = $('#dateFrom').val() || $('#dateFromSm').val();
        const dateToVal = $('#dateTo').val() || $('#dateToSm').val();

        return {
            customerId: customerVal,
            shipmentMode: shipmentVal,
            dateFrom: dateFromVal,
            dateTo: dateToVal,
            searchTerm: $('#searchInput').val()
        };
    }

    // Apply default 3-month quick range BEFORE initializing topGrid
    applyQuickRange('last90', false);

    var topGrid = $.gctlGrid.initFromModel({
        gridId: "JobSettingsTable",
        ajaxData: function (d) {
            $.extend(d, getFilters(false));
        }
    });

    $(document).on('change', '#quickRangeFilter', function () {
        if (isApplyingQuickRange) return;
        const val = $(this).val();
        if (val && val !== 'custom') applyQuickRange(val, true);
    });

    $(document).on('change', '#quickRangeFilterSm', function () {
        if (isApplyingQuickRange) return;
        const val = $(this).val();
        if (val && val !== 'custom') applyQuickRange(val, true);
    });

    $(document).on('change', '#customerFilter, #shipmentModeFilter', function () {
        syncFiltersFromLarge();
        topGrid.ajax.reload();
    });

    $(document).on('change', '#dateFrom, #dateTo', function () {
        if (isApplyingQuickRange) return;
        isApplyingQuickRange = true;
        try {
            syncFiltersFromLarge();
            setQuickRangeDropdowns('custom');
        } finally {
            isApplyingQuickRange = false;
        }
        topGrid.ajax.reload();
    });

    $(document).on('change', '#customerFilterSm, #shipmentModeFilterSm', function () {
        syncFiltersFromSmall();
        topGrid.ajax.reload();
    });

    $(document).on('change', '#dateFromSm, #dateToSm', function () {
        if (isApplyingQuickRange) return;
        isApplyingQuickRange = true;
        try {
            syncFiltersFromSmall();
            setQuickRangeDropdowns('custom');
        } finally {
            isApplyingQuickRange = false;
        }
        topGrid.ajax.reload();
    });

    let searchTimer;
    $(document).on('keyup', '#searchInput', function () {
        clearTimeout(searchTimer);
        searchTimer = setTimeout(function () {
            topGrid.ajax.reload();
        }, 300);
    });

    function syncFiltersFromLarge() {
        $('#customerFilterSm').val($('#customerFilter').val()).trigger('change.select2');
        $('#shipmentModeFilterSm').val($('#shipmentModeFilter').val()).trigger('change.select2');
        $('#dateFromSm').val($('#dateFrom').val());
        $('#dateToSm').val($('#dateTo').val());
    }

    function syncFiltersFromSmall() {
        $('#customerFilter').val($('#customerFilterSm').val()).trigger('change.select2');
        $('#shipmentModeFilter').val($('#shipmentModeFilterSm').val()).trigger('change.select2');
        $('#dateFrom').val($('#dateFromSm').val());
        $('#dateTo').val($('#dateToSm').val());
    }

    //#endregion

    //#region On click populate Form

    $(document).on('click', '.job-detail-link, .btn-view-job', function (e) {
        e.preventDefault();
        const jobId = $(this).data('id');

        $.ajax({
            url: '/DailyJobUpdateEntry/GetJobDetail',
            type: 'GET',
            data: { id: jobId },
            success: function (data) {
                clearForm();
                populateForm(data);
                populateBottomForm(data);
                loadJobTimeline(data.jobNo);
            },
            error: function () {
                alert('Error loading job details');
            }
        });
    });

    //#endregion

    //#region nicher table

    var bottomGrid = $.gctlGrid.initFromModel({
        gridId: "JobStatusTable",
        ajaxData: function (d) {
            $.extend(d, getFilters(true));
        }
    });

    const today = new Date();
    const firstDay = new Date(today.getFullYear(), today.getMonth(), 1);
    const formatDate = (date) => {
        const y = date.getFullYear();
        const m = String(date.getMonth() + 1).padStart(2, '0');
        const d = String(date.getDate()).padStart(2, '0');
        return `${y}-${m}-${d}`;
    };

    $('#dateLoadGridFrom').val(formatDate(firstDay));
    $('#dateLoadGridTo').val(formatDate(today));

    setDate('#dateLoadGridFrom', formatDate(firstDay));
    setDate('#dateLoadGridTo', formatDate(today));

    $(document).on('change keyup', '#customerLoadGridFilter,#dateLoadGridFrom,#dateLoadGridTo,#statusSearchInput', function () {
        bottomGrid.ajax.reload();
    });

    // Re-attach job detail click after draw
    $('#JobStatusTable').on('draw.dt', function () {
        $('.job-no-link').off('click').on('click', function (e) {
            e.preventDefault();
            const jobNo = $(this).data('jobno');
            const id = $(this).data('id');

            $.ajax({
                url: '/DailyJobUpdateEntry/GetJobDetails',
                type: 'GET',
                data: { jobNo: jobNo, id: id },
                success: function (response) {
                    populateForm(response.jobTop);
                    populateBottomForm(response.jobBottom);
                    loadJobTimeline(jobNo);
                    $('#isEditHidden').prop('checked', true);
                },
                error: function (xhr, status, error) {
                    console.error(error);
                }
            });
        });
    });

    $('#deleteBtn').on('click', function (e) {
        e.preventDefault();

        const checkedIds = $('#JobStatusTable tbody .form-check-input:checked').map(function () {
            return $(this).val();
        }).get();

        if (checkedIds.length === 0) {
            toastr.warning('Please select at least one record to delete');
            return;
        }

        if (confirm('Are you sure you want to delete ' + checkedIds.length + ' record(s)?')) {
            $.ajax({
                url: '/DailyJobUpdateEntry/DeleteJobs',
                type: 'POST',
                contentType: 'application/json',
                data: JSON.stringify({ ids: checkedIds }),
                headers: {
                    'RequestVerificationToken': $('input[name="__RequestVerificationToken"]').val()
                },
                success: function (response) {
                    if (response.success) {
                        toastr.success(response.message || 'Records deleted successfully');
                        bottomGrid.ajax.reload();
                    } else {
                        toastr.error(response.message || 'Error deleting records');
                    }
                },
                error: function (xhr) {
                    if (xhr.status === 403) {
                        try {
                            const resp = JSON.parse(xhr.responseText);
                            toastr.error(resp.message || 'You do not have permission to perform this action');
                        } catch (e) {
                            toastr.error('You do not have permission to perform this action');
                        }
                    } else {
                        toastr.error('Error occurred while deleting records');
                    }
                }
            });
        }
    });

    //#endregion

    //#region Submit

    $('.saveBtn').on('click', function (e) {
        e.preventDefault();

        var formData = $('#shipmentForm').serialize();

        $.ajax({
            url: $('#shipmentForm').attr('action'),
            type: $('#shipmentForm').attr('method'),
            data: formData,
            success: function (response) {
                if (response.success) {
                    const savedJobNo = $('#jobNoHidden').val();
                    clearForm();
                    if (topGrid && topGrid.ajax) topGrid.ajax.reload(null, false);
                    if (bottomGrid && bottomGrid.ajax) bottomGrid.ajax.reload(null, false);
                    if (savedJobNo) loadJobTimeline(savedJobNo);
                    toastr.success(response.message || "Shipment saved successfully!");
                }
                else {
                    toastr.warning(response.message || "Shipment not saved!");
                }
            },
            error: function (xhr, status, error) {
                console.error(error);
                toastr.warning("Error occurred while saving shipment.");
            }
        });
    });

    //#endregion

    //#region Master Modals (Place of Loading, Shed/Yard, Freight Charge - SepDocUpdate style)

    let activeMasterConfig = null;
    let initialOptionIds = new Set();

    function openDjuMasterModal(config) {
        const overlay = document.getElementById('djuMasterModalOverlay');
        const iframe = document.getElementById('djuMasterModalIframe');
        const loading = document.getElementById('djuMasterModalLoading');
        const titleEl = document.getElementById('djuMasterModalTitle');
        const iconEl = document.getElementById('djuMasterModalIcon');
        const extLink = document.getElementById('djuMasterModalExternalLink');
        if (!overlay || !iframe) return;

        activeMasterConfig = config;
        initialOptionIds = new Set();
        const targetSel = document.getElementById(config.targetSelectId);
        if (targetSel) {
            Array.from(targetSel.options).forEach(o => { if (o.value) initialOptionIds.add(o.value); });
        }

        if (titleEl) titleEl.textContent = config.title || 'Master Information';
        if (iconEl) iconEl.className = config.icon || 'fas fa-layer-group text-primary me-2';
        if (extLink) extLink.href = config.externalUrl || config.url;
        if (loading) loading.classList.remove('hidden');

        iframe.src = config.url;
        overlay.classList.remove('hidden');
        document.body.style.overflow = 'hidden';
    }

    function closeDjuMasterModal() {
        const overlay = document.getElementById('djuMasterModalOverlay');
        const iframe = document.getElementById('djuMasterModalIframe');
        if (overlay) overlay.classList.add('hidden');
        if (iframe) iframe.src = 'about:blank';
        document.body.style.overflow = '';
        activeMasterConfig = null;
    }

    async function reloadDjuDropdown(selectId, reloadUrl, preferredId) {
        try {
            const res = await fetch(reloadUrl, { headers: { 'X-Requested-With': 'XMLHttpRequest' } });
            if (!res.ok) return;
            const list = await res.json();
            if (!Array.isArray(list)) return;

            const sel = document.getElementById(selectId);
            if (!sel) return;
            const placeholder = sel.getAttribute('data-placeholder') || 'Select';
            const prevVal = sel.value;

            sel.innerHTML = `<option value="">${placeholder}</option>` +
                list.map(item => `<option value="${String(item.id ?? '').replace(/"/g, '&quot;')}">${String(item.name ?? '')}</option>`).join('');

            if (typeof window.reinitCustomDropdownById === 'function') {
                window.reinitCustomDropdownById(selectId);
            }

            let selectVal = preferredId || '';
            if (!selectVal && initialOptionIds.size > 0) {
                const newItem = list.find(i => i.id && !initialOptionIds.has(String(i.id)));
                if (newItem) selectVal = String(newItem.id);
            }
            if (!selectVal) selectVal = prevVal || '';

            if (selectVal) {
                const match = list.find(i => String(i.id) === String(selectVal));
                if (typeof window.setCustomDropdownValue === 'function') {
                    window.setCustomDropdownValue(selectId, selectVal, match ? match.name : selectVal);
                } else {
                    sel.value = selectVal;
                    $(sel).trigger('change');
                }
            }
        } catch (err) {
            console.error('Error reloading dropdown', err);
        }
    }

    function fitDjuMasterModalHeight() {
        const container = document.querySelector('#djuMasterModalOverlay .master-modal-container');
        const iframe = document.getElementById('djuMasterModalIframe');
        const header = document.querySelector('#djuMasterModalOverlay .master-modal-header');
        if (!container || !iframe) return;
        try {
            const iDoc = iframe.contentDocument || iframe.contentWindow.document;
            if (!iDoc || !iDoc.body) return;
            const mainEl = iDoc.querySelector('.main-content, .content-wrapper, section, .card') || iDoc.body;
            const contentH = Math.max(mainEl.scrollHeight || 0, mainEl.offsetHeight || 0, iDoc.body.scrollHeight || 0);
            const headerH = header ? header.offsetHeight : 52;
            const maxH = Math.floor(window.innerHeight * 0.88);
            const minH = 340;
            const desired = Math.min(maxH, Math.max(minH, contentH + headerH + 24));
            container.style.height = desired + 'px';
        } catch (e) {
            container.style.height = '76vh';
        }
    }

    const djuIframe = document.getElementById('djuMasterModalIframe');
    if (djuIframe) {
        djuIframe.addEventListener('load', () => {
            const loading = document.getElementById('djuMasterModalLoading');
            if (loading) loading.classList.add('hidden');
            try {
                const iDoc = djuIframe.contentDocument || djuIframe.contentWindow.document;
                if (iDoc && iDoc.head) {
                    const style = iDoc.createElement('style');
                    style.textContent = `
                        .app-sidebar, .sidebar, #sidebar, .app-topnav, .navbar, header.app-topnav, .breadcrumb-container, .app-footer, footer, #backToTop, .back-to-top, .bottom-nav, .scroll-to-top { display: none !important; }
                        .app-main, .main-content, #main-content, main, .content-wrapper { margin-left: 0 !important; padding: 8px 12px 10px 12px !important; width: 100% !important; max-width: 100% !important; min-height: auto !important; }
                        body, html { background: #ffffff !important; padding: 0 !important; margin: 0 !important; min-height: auto !important; height: auto !important; overflow-x: hidden !important; }
                        section, .container-fluid { padding-bottom: 6px !important; margin-bottom: 0 !important; min-height: auto !important; }
                    `;
                    iDoc.head.appendChild(style);
                }
            } catch (e) { /* cross-origin safe */ }
            setTimeout(fitDjuMasterModalHeight, 120);
            setTimeout(fitDjuMasterModalHeight, 450);
        });
    }

    window.addEventListener('resize', () => {
        const overlay = document.getElementById('djuMasterModalOverlay');
        if (overlay && !overlay.classList.contains('hidden')) fitDjuMasterModalHeight();
    });

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape') {
            const overlay = document.getElementById('djuMasterModalOverlay');
            if (overlay && !overlay.classList.contains('hidden')) closeDjuMasterModal();
        }
    });

    $('#btnDjuMasterModalClose').on('click', closeDjuMasterModal);
    $('#btnDjuMasterModalSync').on('click', async function () {
        if (activeMasterConfig) {
            await reloadDjuDropdown(activeMasterConfig.targetSelectId, activeMasterConfig.reloadUrl);
        }
        closeDjuMasterModal();
    });
    $('#djuMasterModalOverlay').on('mousedown', function (e) {
        if (e.target === this) closeDjuMasterModal();
    });

    // Use capture phase so gc-modal.js never intercepts (+) buttons inside #shipmentForm
    document.addEventListener('click', function (e) {
        const btn = e.target.closest('#shipmentForm .js-quick-add');
        if (!btn) return;
        e.preventDefault();
        e.stopPropagation();
        e.stopImmediatePropagation();

        const target = (btn.getAttribute('data-target') || '').replace(/^#/, '');
        if (target === 'placeOfLoadingId') {
            openDjuMasterModal({
                title: 'Place of Loading Master',
                icon: 'fas fa-map-pin text-primary me-2',
                url: '/CfDefPlaceOfLoading?embedded=1',
                externalUrl: '/CfDefPlaceOfLoading',
                targetSelectId: 'placeOfLoadingId',
                reloadUrl: '/DailyJobUpdateEntry/GetPlaceOfLoadingList'
            });
        } else if (target === 'freightChargeId') {
            openDjuMasterModal({
                title: 'Freight / Payment Terms Master',
                icon: 'fas fa-file-invoice-dollar text-primary me-2',
                url: '/PaymentTerms?embedded=1',
                externalUrl: '/PaymentTerms',
                targetSelectId: 'freightChargeId',
                reloadUrl: '/DailyJobUpdateEntry/GetFreightChargeList'
            });
        } else if (target === 'shedYardId') {
            openDjuMasterModal({
                title: 'Shed / Yard Master',
                icon: 'fas fa-warehouse text-primary me-2',
                url: '/CfDefShedYard?embedded=1',
                externalUrl: '/CfDefShedYard',
                targetSelectId: 'shedYardId',
                reloadUrl: '/DailyJobUpdateEntry/GetShedYardList'
            });
        }
    }, true);

    $('#btnSaveQuickShedYard').on('click', async function () {
        const name = ($('#qaShedYardName').val() || '').trim();
        const shortName = ($('#qaShedYardShortName').val() || '').trim();
        if (!name) {
            toastr.warning('Please enter Shed / Yard name.');
            $('#qaShedYardName').trigger('focus');
            return;
        }
        const $btn = $(this).prop('disabled', true);
        try {
            const fd = new FormData();
            fd.append('shedYardName', name);
            fd.append('shortName', shortName);
            const res = await fetch('/DailyJobUpdateEntry/QuickAddShedYard', {
                method: 'POST',
                body: fd,
                headers: { 'X-Requested-With': 'XMLHttpRequest' }
            });
            const data = await res.json();
            if (data && data.success) {
                await reloadDjuDropdown('shedYardId', '/DailyJobUpdateEntry/GetShedYardList', data.id);
                const modalEl = document.getElementById('quickAddShedYardModal');
                if (modalEl && window.bootstrap) bootstrap.Modal.getOrCreateInstance(modalEl).hide();
                toastr.success('Shed / Yard added successfully!');
            } else {
                toastr.error(data?.message || 'Failed to add Shed / Yard.');
            }
        } catch (err) {
            toastr.error('Error saving Shed / Yard.');
        } finally {
            $btn.prop('disabled', false);
        }
    });

    //#endregion

});

$('#clearBtn').on('click', function (e) {
    e.preventDefault();
    clearForm();
});

//#region Clr
function clearForm() {

    setSelect('#shipmentModeId', '', false);
    $('#isCustomJobNo').prop('checked', false);
    setField('#jobNo', '', false);
    setField('#customerAddress', '', false);
    setField('#jobNoHidden', '', false);
    setDate('#jobDate', '', false);
    setSelect('#customerId', '', false);
    setField('#customerDeliveryAddress', '', false);
    setSelect('#portId', '', false);
    setSelect('#lcUnitId', '', false);
    setDate('#docsReceivedDate', '', false);
    setField('#lcExpNo', '', false);
    setField('#lcValue', '', false);
    setField('#ipEpNo', '', false);
    setDate('#ipDate', '', false);
    setSelect('#importerId', '', false);
    setField('#invoiceNo', '', false);
    setDate('#invoiceDate', '', false);
    setField('#blNo', '', false);
    setDate('#blDate', '', false);
    setField('#beNo', '', false);
    setDate('#beDate', '', false);
    setField('#containerNo', '', false);
    setField('#containerSize', '', false);
    setField('#lcaNo', '', false);
    setDate('#dischargeDate', '', false);
    setSelect('#quantityUnitId', '', false)
    setSelect('#weightUnitId', '', false);
    setSelect('#forwarderId', '', false);
    setField('#materialDescription', '', false);
    setField('#quantity', '', false);
    setField('#weight', '', false);
    setField('#vesselRottNo', '', false);
    setField('#updateRemarks', '', false);
    setDate('#etaDeliveryDate', '', false);
    setDate('#actualDeliveryDate', '', false);
    setDate('#unstuffingDate', '', false);
    setDate('#etdDate', '', false);
    setDate('#Date', '', false);
    setSelect('#placeOfLoadingId', '', false);
    setSelect('#shedYardId', '', false);
    setSelect('#freightChargeId', '', false);
    setSelect('#shipmentStatus', '', false);
    setField('#creationDate', '', false);
    setField('#updatedDate', '', false);
    setField('#autoId', '0', false);
    setTime('#Time', new Date().toTimeString().split(' ')[0], true);
    $('.create-modify-dateshow').addClass('d-none');
    $('#timelineCard').addClass('d-none');
    $('#timelineJobBadge').addClass('d-none').text('');
    $('#timelineStatusBadge').addClass('d-none').text('');
    $('#shipmentTimeline').html('<div class="timeline-line" id="timelineProgressLine" style="width: 0%;"></div>');
}
//#endregion

//#region Function to populate the form with data
function populateBottomForm(data) {
    if (data.etaDeliveryDate) {
        setDate('#etaDeliveryDate', data.etaDeliveryDate.split('T')[0]);
    }
    if (data.actualDeliveryDate) {
        setDate('#actualDeliveryDate', data.actualDeliveryDate.split('T')[0]);
    }
    if (data.unstuffingDate) {
        setDate('#unstuffingDate', data.unstuffingDate.split('T')[0]);
    }
    if (data.etdDate) {
        setDate('#etdDate', data.etdDate.split('T')[0]);
    }
    if (data.date) {
        setDate('#Date', data.date.split('T')[0]);
    }
    if (data.time) {
        const formattedTime = formatTimeToAMPM(data.time);
        setTime('#Time', formattedTime);
    }

    if (data.placeOfLoadingID) {
        setSelect('#placeOfLoadingId', data.placeOfLoadingID);
    }
    if (data.shedYardID) {
        setSelect('#shedYardId', data.shedYardID);
    }
    if (data.freightChargeID) {
        setSelect('#freightChargeId', data.freightChargeID);
    }

    if (data.shipmentStatus) {
        setSelect('#shipmentStatus', data.shipmentStatus);
    }
    setField('#updateRemarks', data.updateRemarks || '', false);

    if (data.autoId) {
        setField('#autoId', data.autoId);
    }
    setField('#creationDate', data.createdAt || '', true);
    setField('#updatedDate', data.updatedAt || '', true);
    if (data.createdAt || data.updatedAt) {
        $('.create-modify-dateshow').removeClass('d-none').each(function () {
            if ($(this).hasClass('d-flex') === false && $(this).find('label').length) {
                $(this).addClass('d-flex');
            }
        });
    } else {
        $('.create-modify-dateshow').addClass('d-none');
    }
}
function formatTimeToAMPM(timeString) {
    // timeString format: "HH:mm:ss"
    const [hour, minute, second] = timeString.split(':');
    let hourNum = parseInt(hour);
    const ampm = hourNum >= 12 ? 'PM' : 'AM';
    hourNum = hourNum % 12;
    if (hourNum === 0) hourNum = 12;

    return `${String(hourNum).padStart(2, '0')}:${minute}:${second} ${ampm}`;
}

function updateShipmentTimeline(jobStatuses) {
    // jobStatuses = array of status objects with status code and datetime

    const statusMap = {
        '01': '#status01-date',
        '02': '#status02-date',
        '03': '#status03-date',
        '04': '#status04-date',
        '05': '#status05-date',
        '06': '#status06-date',
        '07': '#status07-date'
    };

    // Clear all dates first
    Object.values(statusMap).forEach(selector => {
        $(selector).text('-');
    });

    // Update with actual data
    jobStatuses.forEach(status => {
        const selector = statusMap[status.code];
        if (selector) {
            const dateTime = formatDateTimeToDDMMYYYYHHMMSS(status.dateTime);
            $(selector).text(dateTime);
        }
    });

    // Update timeline item states
    updateTimelineStates(jobStatuses);
}

function updateTimelineStates(jobStatuses) {
    const timelineItems = $('.timeline-item');
    let latestStatusCode = '00';

    if (jobStatuses.length > 0) {
        latestStatusCode = jobStatuses[jobStatuses.length - 1].code;
    }

    timelineItems.each(function (index) {
        const statusCode = String(index + 1).padStart(2, '0');
        const $item = $(this);

        if (parseInt(statusCode) < parseInt(latestStatusCode)) {
            $item.removeClass('active pending').addClass('completed');
        } else if (statusCode === latestStatusCode) {
            $item.removeClass('completed pending').addClass('active');
        } else {
            $item.removeClass('completed active').addClass('pending');
        }
    });
}
function loadJobTimeline(jobNo) {

    if (!jobNo) {
        $('#timelineCard').addClass('d-none');
        $('#shipmentTimeline').html('<div class="timeline-line" id="timelineProgressLine" style="width: 0%;"></div>');
        return;
    }

    $.ajax({
        url: '/DailyJobUpdateEntry/GetJobTimeline',
        type: 'GET',
        data: { jobNo: jobNo },
        success: function (data) {
            renderTimeline(data, jobNo);
            $('#timelineCard').removeClass('d-none');
        },
        error: function () {
            $('#timelineCard').addClass('d-none');
        }
    });
}
function renderTimeline(steps, jobNo) {
    const iconMap = {
        completed: 'fas fa-check',
        active: 'fas fa-truck',
        pending: 'fas fa-box'
    };

    if (jobNo) {
        $('#timelineJobBadge').removeClass('d-none').text(jobNo);
    }

    const activeStep = (steps || []).find(s => s.state === 'active')
        || ((steps || []).length && steps.every(s => s.state === 'completed') ? steps[steps.length - 1] : null);
    if (activeStep) {
        const badgeCls = activeStep.state === 'completed' ? 'badge bg-success' : 'badge bg-primary';
        $('#timelineStatusBadge').attr('class', badgeCls).removeClass('d-none').text(activeStep.title);
    } else {
        $('#timelineStatusBadge').addClass('d-none').text('');
    }

    let html = '';

    (steps || []).forEach((step, index) => {
        const icon = iconMap[step.state] || 'fas fa-box';
        const delay = index * 0.15;
        html += `<div class="timeline-item ${step.state}" style="--delay:${delay}s">
            <div class="timeline-marker"><i class="${icon}"></i></div>
            <h6>${step.title}</h6>`;
        html += step.dateText
            ? `<small class="timeline-date">${step.dateText}</small>`
            : `<small class="timeline-date">&nbsp;</small>`;
        html += `</div>`;
    });

    $('#shipmentTimeline').html(html);
}
function populateForm(data) {
    setSelect('#shipmentModeId', data.shipmentModeId, true);
    $('#isCustomJobNo').prop('checked', data.isCustomJobNo === '1' || data.isCustomJobNo === 'true' || data.isCustomJobNo === true).prop('disabled', true);
    setField('#jobNo', data.jobNo || '', true);
    setField('#customerAddress', data.customerAddress || '', true);
    setField('#jobNoHidden', data.jobNo || '', true);
    setDate('#jobDate', data.jobDate || '', true);
    setDate('#lcDate', data.lcDate || '', true);
    setSelect('#customerId', data.customerId, true);
    setField('#customerDeliveryAddress', data.customerDeliveryAddress || '', true);
    setSelect('#portId', data.portId, true);
    setSelect('#lcUnitId', "", true);
    setDate('#docsReceivedDate', data.docsReceivedDate || data.docReceivedDate || '', true);
    setField('#lcExpNo', data.lcExpNo || '', true);
    setField('#lcValue', data.lcValue || '', true);
    setField('#ipEpNo', data.ipEpNo || '', true);
    setDate('#ipDate', data.ipDate || '', true);
    setSelect('#importerId', data.importerId, true);
    setField('#invoiceNo', data.invoiceNo || '', true);
    setDate('#invoiceDate', data.invoiceDate || '', true);
    setField('#blNo', data.blNo || '', true);
    setDate('#blDate', data.blDate || '', true);
    setField('#beNo', data.beNo || '', true);
    setDate('#beDate', data.beDate || '', true);
    setField('#containerNo', data.containerNo || '', true);
    setField('#containerSize', data.containerSize || '', true);
    setField('#lcaNo', data.lcaNo || '', true);
    setDate('#dischargeDate', data.dischargeDate || '', true);
    setSelect('#quantityUnitId', data.quantityUnitId, true);
    setSelect('#weightUnitId', data.weightUnitId, true);
    setSelect('#forwarderId', data.forwarderId, true);
    setField('#materialDescription', data.materialDescription || '', true);
    setField('#quantity', data.quantity || '', true);
    setField('#weight', data.weight || '', true);
    setField('#vesselRottNo', data.vesselRottNo || '', true);
    setField('#read-remarks', data.remarks || '', true);

}
//#endregion