(function ($) {
    'use strict';

    let customerTable = null;
    let suppressReload = false;   // customer dropdown rebuild er somoy extra reload atkabe
    let lookupReq = 0;            // purono ajax response ignore korar jonno

    // Register renderers for CustomGrid
    window.gctlRenderers = window.gctlRenderers || {};

    window.gctlRenderers.renderPhoto = function (data) {
        if (data) {
            var src = (data.startsWith('/') || data.startsWith('http') || data.startsWith('data:'))
                ? (data.startsWith('/') && window.resolveUrl ? window.resolveUrl(data) : data)
                : 'data:image/jpeg;base64,' + data;
            return '<img src="' + src + '" alt="Photo" loading="lazy" class="js-customer-photo-preview" data-src="' + src + '" title="Click to view large photo" style="width:36px;height:36px;border-radius:6px;object-fit:cover;cursor:pointer;transition:transform 0.15s ease,box-shadow 0.15s ease;" onmouseover="this.style.transform=\'scale(1.15)\';this.style.boxShadow=\'0 2px 8px rgba(0,0,0,0.25)\';" onmouseout="this.style.transform=\'scale(1)\';this.style.boxShadow=\'none\';" onerror="this.onerror=null;this.parentElement.innerHTML=\'<span class=\\\'text-muted\\\'>-</span>\';" />';
        }
        return '<span class="text-muted">-</span>';
    };

    window.gctlRenderers.renderContactPerson = function (data) {
        return '<span style="text-align:left; display:block; white-space:pre-line;">' + escapeHtml(data) + '</span>';
    };

    window.gctlRenderers.renderAlignLeft = function (data) {
        return '<span style="text-align:left; display:block;">' + escapeHtml(data) + '</span>';
    };

    window.gctlRenderers.renderCustomerId = function (data) {
        return '<span class="job-no-cell">' + escapeHtml(data) + '</span>';
    };

    $(document).ready(function () {
        initGrid();
        bindEvents();
    });

    function initGrid() {

        if ($.fn.dataTable) {
            $.extend(true, $.fn.dataTable.defaults, { autoWidth: false });
        }

        if ($.gctlGrid && typeof $.gctlGrid.initFromModel === 'function') {
            customerTable = $.gctlGrid.initFromModel({
                gridId: 'customerReportTable',
                ajaxData: function (d) {
                    var filters = getFilterParams();
                    d.customerId = filters.CustomerId;
                    d.customerTypeId = filters.CustomerTypeId;
                },
                onLoaded: function (res) {
                    if (res && res.success) {
                        animateCounter('#statTotalcustomer', res.total || 0);
                        animateCounter('#statinHouse', res.inHouse || 0);
                        animateCounter('#statgeneral', res.general || 0);
                    }
                }
            });
        }
    }

    function bindEvents() {
        // Search Button Click
        $('#btnSearch').on('click', function (e) {
            e.preventDefault();
            reloadGrid();
        });

        // Stat Card Click: shudhu dropdown set korbe, reload + highlight change handler nije korbe
        $('.stat-card').on('click', function () {
            var statusFilter = $(this).data('status-filter') || '';
            var mappedValue = mapStatusToValue(statusFilter);

            // Multi-select: khali hole [], nahole [value]
            setDropdownValue('filterCustomerType', mappedValue ? [mappedValue] : []);
        });

        // Customer Type change: card highlight -> customer dropdown reload -> grid reload (ek bar)
        $('#filterCustomerType').on('change', function () {
            if (suppressReload) return;

            // Sathe sathe card highlight koro
            highlightStatCard(getDropdownValueArray('filterCustomerType'));

            loadCustomersByType().always(function () {
                reloadGrid();
            });
        });

        // Customer change: shudhu grid reload
        $('#filterCustomer').on('change', function () {
            if (suppressReload) return;
            reloadGrid();
        });

        // Export dropdown change (native select)
        $('#filterExportFormat').on('change', function () {
            var val = $(this).val();
            if (val) {
                handleExportAction(val);
            }
        });

        // Export dropdown change (custom-select-2 sibling wrapper click delegation)
        $(document).on('click', '#filterExportFormat ~ .custom-dd-wrapper .custom-dd-option', function () {
            var val = $(this).data('value') || $(this).attr('data-value') || $(this).attr('data-id') || $(this).text().trim();
            setTimeout(function () {
                var currentVal = $('#filterExportFormat').val() || val;
                if (currentVal && currentVal !== 'Select Exp. Format' && currentVal !== '--Select Exp. Format--') {
                    handleExportAction(currentVal);
                }
            }, 30);
        });

        // Modal Download Buttons
        $('#btnCustomerModalDownloadPdf').on('click', function () {
            exportReport('PDF');
        });

        $('#btnCustomerModalDownloadExcel').on('click', function () {
            exportReport('Excel');
        });

        // Hide spinner when PDF finishes loading in iframe
        $('#customerModalPdfFrame').on('load', function () {
            $('#customerModalHeaderSpinner').hide();
        });

        // Clear iframe and spinner when preview modal hides
        $('#customerReportPreviewModal').on('hidden.bs.modal', function () {
            $('#customerModalHeaderSpinner').hide();
            $('#customerModalPdfFrame').attr('src', '');
        });

        // Photo Preview Modal on Click
        $(document).on('click', '.js-customer-photo-preview', function (e) {
            e.preventDefault();
            e.stopPropagation();
            var src = $(this).attr('data-src') || $(this).attr('src');
            if (src) {
                $('#customerPhotoModalImg').attr('src', src);
                var modalEl = document.getElementById('customerPhotoModal');
                if (modalEl) {
                    var modal = bootstrap.Modal.getOrCreateInstance(modalEl);
                    modal.show();
                }
            }
        });
    }

    function reloadGrid() {
        var filters = getFilterParams();
        highlightStatCard(filters.CustomerTypeId);

        if ($.gctlGrid && typeof $.gctlGrid.reload === 'function') {
            $.gctlGrid.reload('customerReportTable', true);
        } else if (customerTable && customerTable.ajax) {
            customerTable.ajax.reload(null, true);
        }
    }

    /* ---------- Cascading: Customer Type -> Customer dropdown ---------- */

    function loadCustomersByType() {
        var types = getDropdownValueArray('filterCustomerType');
        var reqId = ++lookupReq;

        return $.ajax({
            url: '/CustomerReport/GetCustomersByType',
            type: 'GET',
            data: { customerTypeId: types },
            traditional: true   // List<string> binding er jonno
        }).done(function (items) {
            if (reqId !== lookupReq) return; // purono response ignore
            rebuildCustomerDropdown(items || []);
        }).fail(function () {
            showError('Failed to load customers.');
        });
    }

    function rebuildCustomerDropdown(items) {
        var $el = $('#filterCustomer');
        if (!$el.length) return;

        suppressReload = true; // selection clear hole extra reload na hoy
        try {
            // 1) native select er option gulo notun kore boshao
            $el.empty();
            (items || []).forEach(function (i) {
                $el.append($('<option>').val(i.value).text(i.text));
            });
            $el.val([]);

            // 2) custom-select-2 reinitialize (purono wrapper clean kore notun kore init korbe)
            if (typeof window.reinitCustomDropdownById === 'function') {
                window.reinitCustomDropdownById('filterCustomer');
            } else if (typeof window.initCustomDropdowns === 'function') {
                window.initCustomDropdowns($el.parent(), true);
            }
        } finally {
            suppressReload = false;
        }
    }

    /* ---------- Helpers ---------- */

    /* Stat card text ("General" / "In House") converted to dropdown value ("0" / "1") */
    function mapStatusToValue(statusFilter) {
        if (!statusFilter) return '';
        var s = statusFilter.toString().toLowerCase().trim();
        if (s.indexOf('house') !== -1) return '1';
        if (s.indexOf('general') !== -1) return '0';
        return statusFilter;
    }

    /* Helper to safely extract value from custom-select-multi or custom-select-single */
    function getDropdownValue(id) {
        var $el = $('#' + id);
        if (!$el.length) return '';

        var inst = $el.data('customDdInstance');
        if (inst) {
            if (Array.isArray(inst.selected)) {
                return inst.selected.filter(function (v) { return !!v; }).join(',');
            }
            if (inst.selected !== undefined && inst.selected !== null) {
                return String(inst.selected).trim();
            }
        }

        var val = $el.val();
        if (Array.isArray(val)) {
            return val.filter(function (v) { return !!v; }).join(',');
        }

        return (val || '').trim();
    }

    /* Helper to get dropdown value as an array (for multi-select filters expecting List<string>) */
    function getDropdownValueArray(id) {
        var raw = getDropdownValue(id);
        if (!raw) return [];
        return raw.split(',').filter(function (v) { return !!v; });
    }

    /* Helper to set value of a dropdown (string ba array dutoi cholbe) */
    function setDropdownValue(id, value) {
        var $el = $('#' + id);
        if (!$el.length) return;

        var isEmpty = !value || (Array.isArray(value) && value.length === 0);
        var isMulti = $el.hasClass('custom-select-multi') || $el.prop('multiple');

        suppressReload = true;
        try {
            if (isEmpty) {
                $el.val(isMulti ? [] : '');
                if (typeof window.clearCustomDropdownById === 'function') {
                    window.clearCustomDropdownById(id);
                } else if (typeof window.reinitCustomDropdownById === 'function') {
                    window.reinitCustomDropdownById(id);
                }
            } else if (isMulti) {
                var arr = Array.isArray(value) ? value : [String(value)];
                $el.val(arr);
                if (typeof window.reinitCustomDropdownById === 'function') {
                    window.reinitCustomDropdownById(id);
                } else if (typeof window.initCustomDropdowns === 'function') {
                    window.initCustomDropdowns($el.parent(), true);
                }
            } else {
                var singleVal = Array.isArray(value) ? value[0] : value;
                var optText = $el.find('option[value="' + singleVal + '"]').text() || singleVal;
                $el.val(singleVal);
                var inst = $el.data('customDdInstance');
                if (inst && typeof inst.setValue === 'function') {
                    inst.setValue(singleVal, optText);
                } else if (typeof window.setCustomDropdownValue === 'function') {
                    window.setCustomDropdownValue(id, singleVal, optText);
                } else if (typeof window.reinitCustomDropdownById === 'function') {
                    window.reinitCustomDropdownById(id);
                }
            }
        } finally {
            suppressReload = false;
        }

        $el.trigger('change');
    }

    function getFilterParams() {
        return {
            CustomerId: getDropdownValueArray('filterCustomer'),
            CustomerTypeId: getDropdownValueArray('filterCustomerType')
        };
    }

    /* Dropdown selection onujayi upore stat card highlight */
    function highlightStatCard(customerTypeArr) {
        $('.stat-card').removeClass('active-card');

        var arr = Array.isArray(customerTypeArr) ? customerTypeArr : [];

        // Kichu select na korle, ba duita-i select korle => Total Customer
        if (arr.length !== 1) {
            $('.stat-card[data-status-filter=""]').addClass('active-card');
            return;
        }

        var s = String(arr[0]).toLowerCase().trim();

        if (s === '1' || s.indexOf('house') !== -1) {
            $('.stat-card[data-status-filter="In House"]').addClass('active-card');
        } else if (s === '0' || s.indexOf('general') !== -1) {
            $('.stat-card[data-status-filter="General"]').addClass('active-card');
        } else {
            $('.stat-card[data-status-filter=""]').addClass('active-card');
        }
    }

    function animateCounter(selector, target) {
        var $el = $(selector);
        if (!$el.length) return;

        var current = parseInt($el.text().replace(/,/g, ''), 10) || 0;
        var duration = 500;
        var steps = 20;
        var stepTime = duration / steps;
        var diff = target - current;

        var step = 0;
        var timer = setInterval(function () {
            step++;
            var val = Math.round(current + (diff * (step / steps)));
            $el.text(val.toLocaleString());
            if (step >= steps) {
                clearInterval(timer);
                $el.text(target.toLocaleString());
            }
        }, stepTime);
    }

    function getSelectedCustomerIds() {
        var selectedCustomerIds = [];
        $('#customerReportTable tbody input.chk-customer-item:checked, #customerReportTable tbody input[type="checkbox"]:checked').each(function () {
            var val = $(this).val() || $(this).data('id');
            if (val) {
                selectedCustomerIds.push(val);
            }
        });
        return selectedCustomerIds;
    }

    function previewPdf() {
        var filters = getFilterParams();
        var selectedCustomerIds = getSelectedCustomerIds();

        var queryParams = $.param({
            CustomerId: filters.CustomerId,
            CustomerTypeId: filters.CustomerTypeId,
            SelectedCustomerIds: selectedCustomerIds
        }, true);

        var toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        var url = toUrl('/CustomerReport/PreviewPdf?' + queryParams);

        $('#customerModalHeaderSpinner').show();
        $('#customerModalPdfFrame').attr('src', url);
        $('#btnCustomerModalOpenNewTab').attr('href', url);

        var modalEl = document.getElementById('customerReportPreviewModal');
        if (modalEl && typeof bootstrap !== 'undefined') {
            var modalInstance = bootstrap.Modal.getOrCreateInstance(modalEl);
            modalInstance.show();
        } else {
            window.open(url, '_blank');
        }
    }

    function exportReport(format) {
        var filters = getFilterParams();
        var exportFormat = (format || getDropdownValue('filterExportFormat') || $('#filterExportFormat').val() || '').trim();
        if (!exportFormat) exportFormat = 'PDF';

        var selectedCustomerIds = getSelectedCustomerIds();

        var queryParams = $.param({
            CustomerId: filters.CustomerId,
            CustomerTypeId: filters.CustomerTypeId,
            SelectedCustomerIds: selectedCustomerIds,
            exportFormat: exportFormat
        }, true); // traditional: true so arrays serialize correctly for List<string> binding

        var toUrl = u => (window.resolveUrl && typeof window.resolveUrl === 'function') ? window.resolveUrl(u) : u;
        window.location.href = toUrl('/CustomerReport/Export?' + queryParams);
    }

    let lastExportTriggerAt = 0;
    function handleExportAction(action) {
        if (!action) return;
        var now = Date.now();
        if (now - lastExportTriggerAt < 350) return; // duplicate event guard
        lastExportTriggerAt = now;

        var act = String(action).trim().toLowerCase();

        if (act === 'preview') {
            previewPdf();
        } else if (act === 'pdf') {
            exportReport('PDF');
        } else if (act === 'excel') {
            exportReport('Excel');
        } else if (act === 'csv') {
            exportReport('CSV');
        }

        // Reset export dropdown back to placeholder after action
        setTimeout(function () {
            if (typeof window.clearCustomDropdownById === 'function') {
                window.clearCustomDropdownById('filterExportFormat');
            }
            $('#filterExportFormat').val('');
        }, 300);
    }

    function escapeHtml(str) {
        if (!str) return '';
        return $('<div>').text(str).html();
    }

    function showError(msg) {
        if (window.toastr) {
            toastr.error(msg);
        } else {
            console.error(msg);
        }
    }

})(jQuery);
