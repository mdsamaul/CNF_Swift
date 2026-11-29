(function ($) {
    function escapeHtml(str) {
        if (str === null || str === undefined) return '';
        return String(str)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function formatDateTimeHtml(data, iconClass) {
        if (!data) return '<span class="text-muted">-</span>';
        var d = new Date(data);
        if (isNaN(d.getTime())) return escapeHtml(data);
        var day = String(d.getDate()).padStart(2, '0');
        var month = String(d.getMonth() + 1).padStart(2, '0');
        var year = d.getFullYear();
        var hours = d.getHours();
        var minutes = String(d.getMinutes()).padStart(2, '0');
        var seconds = String(d.getSeconds()).padStart(2, '0');
        var ampm = hours >= 12 ? 'PM' : 'AM';
        hours = hours % 12;
        hours = hours ? String(hours).padStart(2, '0') : '12';

        return '<div class="small lh-sm d-inline-block text-start">' +
               '<div class="fw-medium text-dark"><i class="far fa-calendar-alt text-muted me-1"></i>' + day + '/' + month + '/' + year + '</div>' +
               '<div class="text-secondary"><i class="far fa-clock ' + (iconClass || 'text-muted') + ' me-1"></i>' + hours + ':' + minutes + ':' + seconds + ' ' + ampm + '</div>' +
               '</div>';
    }

    // Register renderers for the custom grid
    window.gctlRenderers = window.gctlRenderers || {};

    window.gctlRenderers.formatUserLogId = function (data) {
        if (!data) return '';
        return '<span class="badge bg-light text-secondary border fw-normal">' + escapeHtml(data) + '</span>';
    };

    window.gctlRenderers.formatUserName = function (data) {
        if (!data) return '';
        return '<div class="d-inline-flex align-items-center justify-content-center"><i class="fas fa-user-circle text-primary me-2 fs-6"></i><span class="fw-semibold text-dark">' + escapeHtml(data) + '</span></div>';
    };

    window.gctlRenderers.formatLoginTime = function (data) {
        return formatDateTimeHtml(data, 'text-success');
    };

    window.gctlRenderers.formatLogoutStatus = function (data) {
        if (!data) {
            return '<span class="badge bg-success-subtle text-success border border-success-subtle px-2 py-1"><i class="fas fa-circle text-success me-1" style="font-size: 7px; vertical-align: middle;"></i>Active</span>';
        }
        return formatDateTimeHtml(data, 'text-secondary');
    };

    window.gctlRenderers.formatIp = function (data) {
        if (!data) return '';
        return '<span class="font-monospace text-dark bg-light px-2 py-1 rounded border small"><i class="fas fa-network-wired text-muted me-1 small"></i>' + escapeHtml(data) + '</span>';
    };

    window.gctlRenderers.formatMac = function (data) {
        if (!data) return '';
        return '<span class="font-monospace text-dark bg-light px-2 py-1 rounded border small"><i class="fas fa-microchip text-muted me-1 small"></i>' + escapeHtml(data) + '</span>';
    };

    window.gctlRenderers.formatWorkStation = function (data) {
        if (!data) return '';
        return '<span class="text-truncate d-inline-block small" style="max-width: 140px;" title="' + escapeHtml(data) + '">' + escapeHtml(data) + '</span>';
    };

    window.gctlRenderers.formatDateTime = function (data) {
        if (!data) return '';
        return formatDateTimeHtml(data, 'text-secondary');
    };

    $.userLogs = function (options) {
        const settings = $.extend({
            gridId: "userLogGrid",
            userSelect: "#userSelect",
            clearButton: ".js-user-log-clear",
            reloadButton: ".js-user-log-reload"
        }, options);

        const $sel = $(settings.userSelect);
        const $clearBtn = $(settings.clearButton);
        const $reloadBtn = $(settings.reloadButton);

        // Initialize Custom Grid via $.gctlGrid.initFromModel
        if ($.gctlGrid && typeof $.gctlGrid.initFromModel === 'function') {
            $.gctlGrid.initFromModel({
                gridId: settings.gridId,
                ajaxData: function (d) {
                    var selectedUser = $sel.val();
                    if (selectedUser) {
                        d['employeeIds[0]'] = selectedUser;
                    }
                }
            });
        }

        // Initialize / Reinitialize Custom Dropdown
        if (typeof window.initCustomDropdowns === 'function') {
            window.initCustomDropdowns($sel.parent(), true);
        }

        // Change handler on User Name dropdown
        $sel.on('change', function () {
            $.gctlGrid.reload(settings.gridId, true);
        });

        $(document).on('click', settings.userSelect + ' ~ .custom-dd-wrapper .custom-dd-option, ' +
                                settings.userSelect + ' ~ .custom-dd-wrapper .custom-dd-clear, ' +
                                settings.userSelect + ' ~ .custom-dd-wrapper .custom-dd-clear-icon', function () {
            setTimeout(function () {
                $.gctlGrid.reload(settings.gridId, true);
            }, 50);
        });

        // Clear button handler
        $clearBtn.on('click', function () {
            if (typeof window.clearCustomDropdownById === 'function') {
                window.clearCustomDropdownById(settings.userSelect.replace('#', ''));
            } else {
                $sel.val('').trigger('change');
            }
            $.gctlGrid.reload(settings.gridId, true);
        });

        // Reload button handler
        $reloadBtn.on('click', function () {
            $.gctlGrid.reload(settings.gridId, true);
        });

        return {
            reload: () => $.gctlGrid.reload(settings.gridId, true)
        };
    };
})(jQuery);
