/**
 * C&F Management – Documentation/Job Entry + Document Upload Info
 * Real backend AJAX implementation matching prototype design
 */

(function () {
    'use strict';

    // Utilities
    const $ = (s, r = document) => r.querySelector(s);
    const $$ = (s, r = document) => [...r.querySelectorAll(s)];
    const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

    function getAntiForgeryToken() {
        const tokenInput = document.querySelector('#antiForgeryForm input[name="__RequestVerificationToken"]');
        return tokenInput ? tokenInput.value : '';
    }

    function toast(msg, bad) {
        const c = $('#toasts');
        if (!c) return;
        const t = document.createElement('div');
        t.className = 'toast-msg' + (bad ? ' bad' : '');
        t.textContent = msg;
        c.appendChild(t);
        setTimeout(() => t.remove(), 3200);
    }

    function toIso(d) {
        if (!d) return '';
        const dt = (d instanceof Date) ? d : new Date(d);
        if (isNaN(dt.getTime())) return '';
        const z = new Date(dt.getTime() - dt.getTimezoneOffset() * 6e4);
        return z.toISOString().slice(0, 10);
    }

    function fmtD(v) {
        if (!v) return '—';
        if (typeof v === 'string' && v.includes('/') && v.length <= 10) return v;
        const dt = new Date(v);
        if (isNaN(dt.getTime())) return v || '—';
        const d = String(dt.getDate()).padStart(2, '0');
        const m = String(dt.getMonth() + 1).padStart(2, '0');
        const y = dt.getFullYear();
        return `${d}/${m}/${y}`;
    }

    function fmtN(n) {
        return (+n || 0).toLocaleString('en-US', { maximumFractionDigits: 0 });
    }

    const STATUS_CONFIG = [
        { n: 'Pending', p: 0, c: '#8a97ab' },
        { n: 'In Transit', p: 35, c: '#1d5fb4' },
        { n: 'Customs Clearance', p: 65, c: '#e8930c' },
        { n: 'Delivered', p: 100, c: '#2f9e5b' }
    ];

    function getStatusMeta(name) {
        if (!name) return STATUS_CONFIG[0];
        const s = String(name).toLowerCase().trim();
        if (s.includes('pend') || s === '01') return STATUS_CONFIG[0];
        if (s.includes('transit') || s.includes('shipping') || s.includes('depart') || s === '02' || s === '03' || s === '04') return STATUS_CONFIG[1];
        if (s.includes('clearance') || s.includes('custom') || s.includes('unstuffing') || s.includes('arrived') || s === '05' || s === '06') return STATUS_CONFIG[2];
        if (s.includes('deliver') || s.includes('shipment') || s.includes('complete') || s === '07' || s === '12') return STATUS_CONFIG[3];
        return STATUS_CONFIG.find(sc => sc.n.toLowerCase() === s) || { n: name, p: 20, c: '#1d5fb4' };
    }

    // State
    const S = {
        page: 1,
        size: 10,
        sort: 'JobNo',
        dir: 'desc',
        q: '',
        from: '',
        to: '',
        branch: '',
        mode: '',
        portType: '',
        customer: '',
        status: '',
        expanded: new Set(),
        selected: null,
        totalJobs: 0
    };

    let arrivalsData = [];
    let lastGridRows = [];
    let latestSummary = null;
    let currentStep = 0;
    const STEPS_COUNT = 4;

    /* =====================================================================
       QUICK RANGE & FILTERS
       ===================================================================== */
    function getRangeForPreset(name) {
        const today = new Date();
        const end = new Date(today.getFullYear(), today.getMonth(), today.getDate());
        const toISO = d => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
        const toDMY = d => `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')}/${d.getFullYear()}`;

        switch (name) {
            case 'thisMonth': {
                const from = new Date(today.getFullYear(), today.getMonth(), 1);
                return { from: toDMY(from), to: toDMY(end) };
            }
            case 'last7': {
                const from = new Date(today);
                from.setDate(today.getDate() - 6);
                return { from: toDMY(from), to: toDMY(end) };
            }
            case 'last30': {
                const from = new Date(today);
                from.setDate(today.getDate() - 29);
                return { from: toDMY(from), to: toDMY(end) };
            }
            case 'last90': {
                const from = new Date(today);
                from.setMonth(today.getMonth() - 2);
                return { from: toDMY(from), to: toDMY(end) };
            }
            case 'fytd': {
                let fiscalYear = today.getFullYear();
                if (today.getMonth() < 6) fiscalYear -= 1;
                const fiscalStart = new Date(fiscalYear, 6, 1);
                return { from: toDMY(fiscalStart), to: toDMY(end) };
            }
            case 'lastYear': {
                const from = new Date(today.getFullYear() - 1, 0, 1);
                const to = new Date(today.getFullYear() - 1, 11, 31);
                return { from: toDMY(from), to: toDMY(to) };
            }
            case 'custom':
            default:
                return { from: S.from || '', to: S.to || '' };
        }
    }

    let isQuickRangeApplying = false;

    function getDateFilterValue(selector) {
        const el = document.querySelector(selector);
        if (!el) return '';
        const fp = (window.jQuery ? window.jQuery(el).data('customFpInstance') : null) || el._flatpickr;
        if (fp && fp.selectedDates && fp.selectedDates.length > 0) {
            const dt = fp.selectedDates[0];
            const y = dt.getFullYear();
            const m = ('0' + (dt.getMonth() + 1)).slice(-2);
            const d = ('0' + dt.getDate()).slice(-2);
            return `${y}-${m}-${d}`;
        }
        if (window.custom_Datepicker && typeof window.custom_Datepicker.getValue === 'function') {
            const v = window.custom_Datepicker.getValue(selector);
            if (v) {
                const s = String(v).trim();
                const dmy = s.match(/^(\d{1,2})[\/\-](\d{1,2})[\/\-](\d{4})/);
                if (dmy) {
                    return `${dmy[3]}-${('0' + dmy[2]).slice(-2)}-${('0' + dmy[1]).slice(-2)}`;
                }
                return s;
            }
        }
        const s = String(el.value || '').trim();
        if (!s) return '';
        const dmy = s.match(/^(\d{1,2})[\/\-](\d{1,2})[\/\-](\d{4})/);
        if (dmy) {
            return `${dmy[3]}-${('0' + dmy[2]).slice(-2)}-${('0' + dmy[1]).slice(-2)}`;
        }
        return s;
    }

    function setDateFilterValue(selector, val) {
        const el = typeof selector === 'string' ? document.querySelector(selector) : selector;
        if (!el) return;
        let date = null;
        if (val instanceof Date) {
            date = val;
        } else if (typeof val === 'string' && val.trim()) {
            const s = val.trim();
            const dmy = s.match(/^(\d{1,2})[\/\-](\d{1,2})[\/\-](\d{4})/);
            if (dmy) {
                date = new Date(+dmy[3], +dmy[2] - 1, +dmy[1]);
            } else {
                date = new Date(s);
            }
        }
        const pad = n => String(n).padStart(2, '0');
        const dStr = (date && !isNaN(date.getTime()))
            ? `${pad(date.getDate())}/${pad(date.getMonth() + 1)}/${date.getFullYear()}`
            : (val || '');

        const fp = (window.jQuery ? window.jQuery(el).data('customFpInstance') : null) || el._flatpickr;
        if (fp) {
            if (date && !isNaN(date.getTime())) {
                fp.setDate(date, false);
            } else {
                fp.clear();
            }
            if (fp.altInput) {
                fp.altInput.value = dStr;
            }
        }
        el.value = dStr;
        if (window.jQuery) {
            window.jQuery(el).trigger('change');
        }
    }

    function getDropdownFilterValue(id) {
        const el = document.getElementById(id);
        if (!el) return '';
        if (window.jQuery) {
            const $el = window.jQuery(el);
            const inst = $el.data('customDdInstance');
            if (inst && Array.isArray(inst.selected)) {
                return inst.selected.filter(Boolean).join(',');
            }
            const val = $el.val();
            if (Array.isArray(val)) {
                return val.filter(Boolean).join(',');
            }
            return (val || '').trim();
        }
        return (el.value || '').trim();
    }

    function syncFilterState() {
        S.from = getDateFilterValue('#fFrom');
        S.to = getDateFilterValue('#fTo');
        S.branch = getDropdownFilterValue('fBranch');
        S.mode = getDropdownFilterValue('fMode');
        S.portType = getDropdownFilterValue('fPortType');
        S.customer = getDropdownFilterValue('fCustomer');
        S.status = getDropdownFilterValue('fStatus');
    }

    function applyQuickRange(name) {
        isQuickRangeApplying = true;
        const preset = getRangeForPreset(name);
        setDateFilterValue('#fFrom', preset.from);
        setDateFilterValue('#fTo', preset.to);
        S.from = getDateFilterValue('#fFrom');
        S.to = getDateFilterValue('#fTo');
        if (typeof window.setCustomDropdownValue === 'function') {
            const labelMap = {
                'last90': 'Last 3 months',
                'thisMonth': 'This month',
                'last7': 'Last 7 days',
                'last30': 'Last 30 days',
                'fytd': 'Fiscal year to date',
                'lastYear': 'Last year',
                'custom': 'Custom'
            };
            window.setCustomDropdownValue('fQuickRange', name, labelMap[name] || name);
        } else if ($('#fQuickRange')) {
            $('#fQuickRange').value = name;
        }
        isQuickRangeApplying = false;
    }

    function setupFilterListeners() {
        const $jq = window.jQuery;
        if ($jq) {
            $jq(document).on('change', '#fBranch, #fMode, #fPortType, #fCustomer, #fStatus', function () {
                S.page = 1;
                refreshAll();
            });

            $jq(document).on('change', '#fQuickRange', function () {
                const val = $jq(this).val();
                if (val === 'custom') {
                    S.from = getDateFilterValue('#fFrom');
                    S.to = getDateFilterValue('#fTo');
                } else {
                    applyQuickRange(val);
                }
                S.page = 1;
                refreshAll();
            });

            $jq(document).on('change', '#fFrom, #fTo', function () {
                if (isQuickRangeApplying) return;
                if (typeof window.setCustomDropdownValue === 'function') {
                    window.setCustomDropdownValue('fQuickRange', 'custom', 'Custom');
                } else if ($('#fQuickRange')) {
                    $('#fQuickRange').value = 'custom';
                }
                S.page = 1;
                refreshAll();
            });
        } else {
            ['fBranch', 'fMode', 'fPortType', 'fCustomer', 'fStatus'].forEach(id => {
                const el = document.getElementById(id);
                if (el) el.addEventListener('change', () => { S.page = 1; refreshAll(); });
            });
            const qr = document.getElementById('fQuickRange');
            if (qr) qr.addEventListener('change', e => {
                const val = e.target.value;
                if (val === 'custom') {
                    S.from = getDateFilterValue('#fFrom');
                    S.to = getDateFilterValue('#fTo');
                } else {
                    applyQuickRange(val);
                }
                S.page = 1;
                refreshAll();
            });
            ['fFrom', 'fTo'].forEach(id => {
                const el = document.getElementById(id);
                if (el) el.addEventListener('change', () => { S.page = 1; refreshAll(); });
            });
        }

        const resetBtn = document.getElementById('fReset');
        if (resetBtn) {
            resetBtn.addEventListener('click', () => {
                S.q = '';
                S.branch = '';
                S.mode = '';
                S.portType = '';
                S.customer = '';
                S.status = '';
                S.page = 1;

                if (typeof window.clearCustomDropdownById === 'function') {
                    window.clearCustomDropdownById('fBranch');
                    window.clearCustomDropdownById('fMode');
                    window.clearCustomDropdownById('fPortType');
                    window.clearCustomDropdownById('fCustomer');
                    window.clearCustomDropdownById('fStatus');
                    window.setCustomDropdownValue('fQuickRange', 'last90', 'Last 3 months');
                } else if ($jq) {
                    $jq('#fBranch, #fMode, #fPortType, #fCustomer, #fStatus').val('').trigger('change');
                    $jq('#fQuickRange').val('last90');
                }

                applyQuickRange('last90');
                refreshAll();
                toast('Filters reset');
            });
        }

        const exportBtn = $('#exportBtn');
        const exportMenu = $('#exportMenu');
        if (exportBtn && exportMenu) {
            exportBtn.addEventListener('click', e => {
                e.stopPropagation();
                exportMenu.classList.toggle('hidden');
            });
            document.addEventListener('click', () => exportMenu.classList.add('hidden'));

            $$('#exportMenu button').forEach(btn => {
                btn.addEventListener('click', () => {
                    const type = btn.dataset.exp;
                    if (type === 'print') {
                        window.print();
                    } else if (type === 'pdf') {
                        const q = buildQueryParams();
                        window.open('/SepDocUpdate/ExportPdf?' + q.toString(), '_blank');
                    } else if (type === 'excel') {
                        const q = buildQueryParams();
                        window.open('/SepDocUpdate/ExportExcel?' + q.toString(), '_blank');
                    }
                });
            });
        }

        const pageSizeSelect = $('#pageSize');
        if (pageSizeSelect) {
            pageSizeSelect.addEventListener('change', e => {
                S.size = +e.target.value;
                S.page = 1;
                loadGrid();
            });
        }

        const gridSearch = $('#gridSearchInput');
        if (gridSearch) {
            let searchTimer;
            gridSearch.addEventListener('input', e => {
                clearTimeout(searchTimer);
                searchTimer = setTimeout(() => {
                    S.q = e.target.value.trim();
                    S.page = 1;
                    loadGrid();
                }, 300);
            });
        }

        const pager = $('#pager');
        if (pager) {
            pager.addEventListener('click', e => {
                const btn = e.target.closest('button');
                if (btn && !btn.disabled && btn.dataset.p) {
                    S.page = +btn.dataset.p;
                    loadGrid();
                }
            });
        }

        $$('#grid th[data-sort]').forEach(th => {
            th.addEventListener('click', () => {
                const col = th.dataset.sort;
                S.dir = (S.sort === col && S.dir === 'asc') ? 'desc' : 'asc';
                S.sort = col;
                loadGrid();
            });
        });

        const arrivalSearch = $('#arrivalSearch');
        if (arrivalSearch) {
            arrivalSearch.addEventListener('input', e => {
                renderArrivals(e.target.value.toLowerCase().trim());
            });
        }
    }

    function buildQueryParams() {
        syncFilterState();
        const p = new URLSearchParams();
        if (S.from) p.append('dateFrom', S.from);
        if (S.to) p.append('dateTo', S.to);
        if (S.customer) p.append('customerId', S.customer);
        if (S.mode) p.append('shipmentMode', S.mode);
        if (S.q) p.append('search', S.q);
        if (S.status) p.append('jobStatus', S.status);
        if (S.branch) p.append('branch', S.branch);
        if (S.portType) p.append('portType', S.portType);
        return p;
    }

    function refreshAll() {
        loadDashboardSummary();
        loadGrid();
    }

    /* =====================================================================
       DASHBOARD SUMMARY & PANELS
       ===================================================================== */
    async function loadDashboardSummary() {
        try {
            const params = buildQueryParams();
            const res = await fetch('/SepDocUpdate/GetDashboardSummary?' + params.toString(), {
                headers: { 'X-Requested-With': 'XMLHttpRequest' }
            });
            if (!res.ok) return;
            const data = await res.json();
            if (!data) return;
            latestSummary = data;
            renderKPIs(data);
            renderModesPanel(data.modeBreakdown || data.ModeBreakdown || []);
            renderStatusPanel(data.statusBreakdown || data.StatusBreakdown || [], data.totalJobs || data.TotalJobs);
            arrivalsData = data.upcomingArrivals || data.UpcomingArrivals || [];
            renderArrivals();
        } catch (err) {
            console.error('Failed to load dashboard summary', err);
        }
    }

    function renderKPIs(d) {
        const kpisEl = $('#kpis');
        if (!kpisEl) return;

        const totalVal = Number(d.totalInvoiceValueBDT ?? d.TotalInvoiceValueBDT ?? d.totalInvoiceValueBdt ?? d.totalInvoiceValue ?? 0);
        const total = Number(d.totalJobs ?? d.TotalJobs ?? 0);
        const pending = Number(d.pendingJobs ?? d.PendingJobs ?? 0);
        const inTransit = Number(d.inTransitJobs ?? d.InTransitJobs ?? 0);
        const delivered = Number(d.deliveredJobs ?? d.DeliveredJobs ?? 0);
        const avgDays = (d.avgClearanceDays != null && d.avgClearanceDays > 0) ? `${Number(d.avgClearanceDays).toFixed(1)} days` : '5.0 days';
        const otp = Number(d.onTimeDeliveryRate ?? d.OnTimeDeliveryRate ?? 0);
        const docsPending = Number(d.docsPendingJobs ?? d.DocsPendingJobs ?? 0);
        const arr7 = Number(d.arrivalsNext7Days ?? d.ArrivalsNext7Days ?? 0);
        const valFormatted = totalVal >= 1e9 ? (totalVal / 1e9).toFixed(2) + ' B' : (totalVal >= 1e6 ? (totalVal / 1e6).toFixed(2) + ' M' : fmtN(totalVal));

        const kpis = [
            { l: 'Total Jobs', v: fmtN(total), s: 'Filtered jobs', ic: '📁', c: '#1d5fb4', filter: 'clear', val: '' },
            { l: 'Pending', v: fmtN(pending), s: 'Not yet started', ic: '⏳', c: '#8a97ab', filter: 'status', val: 'Pending' },
            { l: 'In Transit', v: fmtN(inTransit), s: 'On the way to port', ic: '🚚', c: '#1d5fb4', filter: 'status', val: 'In Transit' },
            { l: 'Delivered', v: fmtN(delivered), s: 'Completed jobs', ic: '✅', c: '#2f9e5b', filter: 'status', val: 'Delivered' },
            { l: 'Avg Clearance Time', v: avgDays, s: 'ETA → delivery', ic: '⏱', c: '#7a4bd1', filter: '', val: '' },
            { l: 'On-Time Delivery', v: `${otp}%`, s: delivered ? `${Math.round((otp / 100) * delivered)} of ${delivered} delivered` : '0 of 0 delivered', ic: '🎯', c: '#0e9f8e', filter: '', val: '' },
            { l: 'Docs Pending', v: fmtN(docsPending), s: 'Jobs missing documents', ic: '📄', c: '#d64545', filter: 'status', val: 'DocsPending' },
            { l: 'Arrivals in 7 Days', v: fmtN(arr7), s: 'Not yet delivered', ic: '🛬', c: '#1d5fb4', filter: 'clear', val: 'arrivals' },
            { l: 'Total Invoice Value', v: valFormatted, s: `BDT, ${fmtN(total)} jobs`, ic: '💰', c: '#14407a', filter: '', val: '' }
        ];

        kpisEl.innerHTML = kpis.map(k => `
            <div class="card kpi" style="--c:${k.c}" data-filter="${k.filter || ''}" data-value="${k.val || ''}" title="${k.filter ? 'Click to filter' : ''}">
                <div class="top"><div class="l">${esc(k.l)}</div><div class="ic">${k.ic}</div></div>
                <div class="v">${esc(k.v)}</div>
                <div class="s">${esc(k.s)}</div>
            </div>
        `).join('');

        $$('#kpis .kpi[data-filter]').forEach(el => {
            el.addEventListener('click', () => {
                const f = el.dataset.filter;
                const v = el.dataset.value;
                if (f === 'status') {
                    S.status = (S.status === v) ? '' : v;
                    if (typeof window.setCustomDropdownValue === 'function') {
                        if (S.status) {
                            window.setCustomDropdownValue('fStatus', S.status, S.status);
                        } else {
                            window.clearCustomDropdownById('fStatus');
                        }
                    } else if ($('#fStatus')) {
                        $('#fStatus').value = S.status;
                    }
                } else if (f === 'clear') {
                    S.mode = '';
                    S.status = '';
                    if (typeof window.clearCustomDropdownById === 'function') {
                        window.clearCustomDropdownById('fMode');
                        window.clearCustomDropdownById('fStatus');
                    } else {
                        if ($('#fMode')) $('#fMode').value = '';
                        if ($('#fStatus')) $('#fStatus').value = '';
                    }
                }
                S.page = 1;
                refreshAll();
            });
        });
    }

    function renderModesPanel(modes) {
        const el = $('#pModes');
        if (!el) return;

        let list = (modes && Array.isArray(modes)) ? modes : [];
        let normalized = list.map(m => ({
            id: m.shipmentModeId || m.ShipmentModeId || m.modeId || m.ModeId || '',
            name: m.shipmentMode || m.ShipmentMode || m.modeName || m.ModeName || m.mode || m.Mode || m.name || m.Name || 'Unassigned',
            count: Number(m.jobCount ?? m.JobCount ?? m.count ?? m.Count ?? 0)
        }));

        normalized = normalized.filter(m => m.name && m.count > 0);
        if (!normalized.length) {
            el.innerHTML = '<div class="empty">No mode data available</div>';
            return;
        }

        const mx = Math.max(1, ...normalized.map(m => m.count));
        el.innerHTML = normalized
            .sort((a, b) => b.count - a.count)
            .map(m => {
                const pct = Math.round((m.count / mx) * 100);
                const filterVal = m.id || m.name;
                return `
                    <div class="bar-row mode-filter" data-filter="mode" data-id="${esc(m.id)}" data-value="${esc(filterVal)}" title="Click to filter by ${esc(m.name)}">
                        <span title="${esc(m.name)}" style="overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-size:12px;color:var(--ink)">${esc(m.name)}</span>
                        <div class="bar"><i style="width:${pct}%"></i></div>
                        <b style="font-size:12px;text-align:right;color:var(--ink);white-space:nowrap;min-width:35px;">${fmtN(m.count)}</b>
                    </div>
                `;
            }).join('');
    }

    function renderStatusPanel(statuses, totalCount) {
        const el = $('#pStatus');
        if (!el) return;

        let list = (statuses && Array.isArray(statuses)) ? statuses.map(s => {
            const sName = s.statusName || s.StatusName || s.name || s.Name || '';
            const meta = getStatusMeta(sName);
            return {
                name: sName,
                count: Number(s.jobCount ?? s.JobCount ?? s.count ?? s.Count ?? 0),
                color: s.color || s.Color || s.colorHex || s.ColorHex || meta.c
            };
        }) : [];

        // Ensure all 4 canonical statuses exist in list
        STATUS_CONFIG.forEach(sc => {
            if (!list.some(s => s.name.toLowerCase() === sc.n.toLowerCase())) {
                list.push({ name: sc.n, color: sc.c, count: 0 });
            }
        });

        // Reorder list according to STATUS_CONFIG order
        list.sort((a, b) => {
            const ia = STATUS_CONFIG.findIndex(sc => sc.n.toLowerCase() === a.name.toLowerCase());
            const ib = STATUS_CONFIG.findIndex(sc => sc.n.toLowerCase() === b.name.toLowerCase());
            if (ia >= 0 && ib >= 0) return ia - ib;
            if (ia >= 0) return -1;
            if (ib >= 0) return 1;
            return a.name.localeCompare(b.name);
        });

        const sumCounts = list.reduce((acc, s) => acc + s.count, 0);
        const total = totalCount || sumCounts || 0;
        const effectiveTotal = sumCounts > 0 ? sumCounts : (total > 0 ? total : 0);

        let acc = 0;
        const validWithCount = list.filter(s => s.count > 0);
        let grad = '#e2e8f0 0 100%';
        if (effectiveTotal > 0 && validWithCount.length) {
            const parts = [];
            validWithCount.forEach((s, idx) => {
                const startPct = (acc / effectiveTotal) * 100;
                acc += s.count;
                const endPct = (idx === validWithCount.length - 1) ? 100 : (acc / effectiveTotal) * 100;
                parts.push(`${s.color} ${startPct.toFixed(1)}% ${endPct.toFixed(1)}%`);
            });
            grad = parts.join(',');
        }

        el.innerHTML = `
            <div class="donut-wrap">
                <div class="donut" data-filter="status" data-value="" data-total="${total}" style="background:conic-gradient(${grad})" title="Click to clear status filter"></div>
                <div class="legend">
                    ${list.map(s => `
                        <div class="legend-item" data-filter="status" data-value="${esc(s.name)}" title="Click to filter by ${esc(s.name)}">
                            <b style="background:${s.color}"></b>
                            <span>${esc(s.name)}</span>
                            <strong>${s.count}</strong>
                        </div>
                    `).join('')}
                </div>
            </div>
        `;
    }

    function renderArrivals(q = '') {
        const el = $('#pArrivals');
        if (!el) return;

        const today = new Date();
        const todayIso = toIso(today);
        const in7Date = new Date(today.getTime() + 7 * 864e5);
        const in7Iso = toIso(in7Date);

        let list = (arrivalsData && arrivalsData.length) ? [...arrivalsData] : [];
        if (!list.length && lastGridRows.length) {
            list = lastGridRows.filter(j => {
                const etaIso = toIso(j.eta);
                return etaIso && etaIso >= todayIso && etaIso <= in7Iso && !((j.jobStatus || j.status || '').toLowerCase().includes('deliver'));
            }).map(j => ({
                tc: j.tc,
                jobNo: j.jobNo,
                customerName: j.customerName || j.customer,
                portName: j.portName || j.port,
                shipmentMode: j.shipmentMode || j.mode,
                eta: j.eta,
                etaFormatted: fmtD(j.eta),
                daysLeft: Math.round((new Date(j.eta) - today) / 864e5)
            }));
        }

        if (q) {
            const query = q.toLowerCase();
            list = list.filter(a =>
                (a.jobNo || '').toLowerCase().includes(query) ||
                (a.customerName || '').toLowerCase().includes(query) ||
                (a.portName || '').toLowerCase().includes(query) ||
                (a.shipmentMode || '').toLowerCase().includes(query)
            );
        }

        if (!list.length) {
            el.innerHTML = '<div class="empty">No upcoming arrivals in the next 7 days</div>';
            return;
        }

        list.sort((a, b) => (toIso(a.eta)).localeCompare(toIso(b.eta)));

        el.innerHTML = list.slice(0, 5).map(a => {
            const dt = a.eta ? new Date(a.eta) : null;
            let dText = '—';
            if (dt && !isNaN(dt.getTime())) {
                const diffDays = Math.round((new Date(dt).setHours(0, 0, 0, 0) - new Date(today).setHours(0, 0, 0, 0)) / 864e5);
                dText = diffDays <= 0 ? 'Today' : (diffDays === 1 ? 'Tomorrow' : `In ${diffDays}d`);
            } else if (a.daysLeft != null) {
                dText = a.daysLeft <= 0 ? 'Today' : (a.daysLeft === 1 ? 'Tomorrow' : `In ${a.daysLeft}d`);
            }
            const mode = a.shipmentMode || a.ShipmentMode || a.mode || a.Mode || '';
            const port = a.portName || a.PortName || a.port || a.Port || '';
            const cust = a.customerName || a.CustomerName || a.customer || a.Customer || 'Customer';
            const etaFmt = a.etaFormatted || fmtD(a.eta) || '';
            return `
                <div class="arr" data-tc="${a.tc || ''}" data-jobno="${esc(a.jobNo)}" style="cursor:pointer" title="Click to view/edit job (ETA: ${esc(etaFmt)})">
                    <span class="d" style="min-width:62px">${dText}</span>
                    <span class="t">
                        <div style="display:flex;align-items:center;gap:6px;flex-wrap:wrap">
                            <b>${esc(a.jobNo)}</b>
                            ${etaFmt ? `<span style="font-size:11px;color:var(--brand2);font-weight:600;background:var(--soft);padding:1px 6px;border-radius:4px">${esc(etaFmt)}</span>` : ''}
                        </div>
                        <div class="hint">${esc(cust)}${port ? ' · ' + esc(port) : ''}</div>
                    </span>
                    ${mode ? `<span class="badge">${esc(mode)}</span>` : ''}
                </div>
            `;
        }).join('');
    }

    function setupPanelDelegation() {
        const pModesEl = $('#pModes');
        if (pModesEl) {
            pModesEl.addEventListener('click', e => {
                const el = e.target.closest('.mode-filter');
                if (!el) return;
                const value = el.dataset.value;
                S.mode = (S.mode === value) ? '' : value;
                if (typeof window.setCustomDropdownValue === 'function') {
                    if (S.mode) {
                        const label = el.querySelector('span')?.textContent?.trim() || S.mode;
                        window.setCustomDropdownValue('fMode', S.mode, label);
                    } else {
                        window.clearCustomDropdownById('fMode');
                    }
                } else if ($('#fMode')) {
                    $('#fMode').value = S.mode;
                }
                S.page = 1;
                refreshAll();
            });
        }

        const pStatusEl = $('#pStatus');
        if (pStatusEl) {
            pStatusEl.addEventListener('click', e => {
                const el = e.target.closest('[data-filter="status"]');
                if (!el) return;
                const value = el.dataset.value;
                if (!value) {
                    S.status = '';
                } else {
                    S.status = (S.status === value) ? '' : value;
                }
                if (typeof window.setCustomDropdownValue === 'function') {
                    if (S.status) {
                        window.setCustomDropdownValue('fStatus', S.status, S.status);
                    } else {
                        window.clearCustomDropdownById('fStatus');
                    }
                } else if ($('#fStatus')) {
                    $('#fStatus').value = S.status;
                }
                S.page = 1;
                refreshAll();
            });
        }

        const pArrivalsEl = $('#pArrivals');
        if (pArrivalsEl) {
            pArrivalsEl.addEventListener('click', e => {
                const row = e.target.closest('.arr');
                if (!row) return;
                const tc = row.dataset.tc;
                if (tc) openJob(tc);
            });
        }

        const tog = $('#arrivalSearchToggle'), hdr = $('#arrivalHeader'), inp = $('#arrivalSearch');
        if (tog && hdr && inp) {
            tog.addEventListener('click', e => {
                e.stopPropagation();
                const open = hdr.classList.toggle('search-open');
                if (open) { inp.focus(); } else { inp.value = ''; renderArrivals(); }
            });
            inp.addEventListener('input', e => renderArrivals(e.target.value.toLowerCase().trim()));
            inp.addEventListener('keydown', e => {
                if (e.key === 'Escape') {
                    hdr.classList.remove('search-open');
                    inp.value = '';
                    renderArrivals();
                }
            });
        }
    }

    /* =====================================================================
       JOBS GRID & ROW EXPANSION
       ===================================================================== */
    async function loadGrid() {
        const tbody = $('#gridBody');
        if (!tbody) return;
        tbody.innerHTML = '<tr><td colspan="8" style="text-align:center;padding:24px;color:var(--muted)">Loading jobs...</td></tr>';

        try {
            syncFilterState();
            const formData = new FormData();
            formData.append('pageNumber', S.page);
            formData.append('pageSize', S.size);
            formData.append('sortColumn', S.sort);
            formData.append('sortOrder', S.dir);
            if (S.from) formData.append('dateFrom', S.from);
            if (S.to) formData.append('dateTo', S.to);
            if (S.customer) formData.append('customerId', S.customer);
            if (S.mode) formData.append('shipmentMode', S.mode);
            if (S.q) formData.append('searchTerm', S.q);
            if (S.status) formData.append('jobStatus', S.status);
            if (S.branch) formData.append('branch', S.branch);
            if (S.portType) formData.append('portType', S.portType);

            const token = getAntiForgeryToken();
            const res = await fetch('/SepDocUpdate/GetJobs', {
                method: 'POST',
                headers: {
                    'RequestVerificationToken': token,
                    'X-Requested-With': 'XMLHttpRequest'
                },
                body: formData
            });

            if (!res.ok) {
                console.error('GetJobs request failed with status:', res.status, res.statusText);
                tbody.innerHTML = '<tr><td colspan="8" style="text-align:center;padding:20px;color:var(--danger)">Error loading data</td></tr>';
                return;
            }

            const json = await res.json();
            const rows = json.data || [];
            const total = json.recordsFiltered != null ? json.recordsFiltered : json.recordsTotal || 0;
            S.totalJobs = total;
            lastGridRows = rows;

            renderGridRows(rows, total);
            if (json.summary) {
                latestSummary = json.summary;
                renderKPIs(json.summary);
                renderModesPanel(json.summary.modeBreakdown || json.summary.ModeBreakdown || []);
                renderStatusPanel(json.summary.statusBreakdown || json.summary.StatusBreakdown || [], json.summary.totalJobs || total);
                arrivalsData = json.summary.upcomingArrivals || json.summary.UpcomingArrivals || [];
                renderArrivals();
            }
        } catch (err) {
            console.error('Grid fetch error', err);
            tbody.innerHTML = '<tr><td colspan="8" style="text-align:center;padding:20px;color:var(--danger)">Failed to communicate with server</td></tr>';
        }
    }

    function buildDetailRowHtml(j) {
        if (!j) return '';
        return `
            <tr class="detail">
                <td colspan="8">
                    <div class="dgrid">
                        <div><span>LC No</span>${esc(j.lcNo) || '—'}</div>
                        <div><span>Invoice No</span>${esc(j.invoiceNo) || '—'}</div>
                        <div><span>B/L No</span>${esc(j.billNo || j.blNo) || '—'}</div>
                        <div><span>Container</span>${esc(j.containerNo || '')} ${esc(j.containerSize || '')}</div>
                        <div><span>Material</span>${esc(j.materialDescription) || '—'}</div>
                        <div><span>Qty</span>${j.quantity1 ? j.quantity1 + ' ' + (j.unit1 || '') : '—'}</div>
                        <div><span>Weight</span>${j.quantity2 ? j.quantity2 + ' ' + (j.unit2 || '') : '—'}</div>
                        <div><span>Vessel</span>${esc(j.vesselName) || '—'}</div>
                        <div><span>ETA</span>${fmtD(j.eta)}</div>
                        <div><span>Delivery Address</span>${esc(j.deliveryLocationCode) || '—'}</div>
                        <div><span>Branch</span>${esc(j.branchCode) || '—'}</div>
                        <div><span>Required Delivery</span>${fmtD(j.estimatedDeliveryDate)}</div>
                        <div><span>Delivered On</span>${fmtD(j.actualDeliveryDate)}</div>
                        <div><span>Receiptable Exp.</span>${esc(j.isReceiptableExpense) || '—'}</div>
                        <div style="grid-column:1/-1"><span>Remarks</span>${esc(j.remarks) || '—'}</div>
                    </div>
                </td>
            </tr>
        `;
    }

    function renderGridRows(rows, total) {
        const tbody = $('#gridBody');
        if (!tbody) return;

        if (!rows.length) {
            tbody.innerHTML = '<tr><td colspan="8"><div style="text-align:center;padding:28px;color:var(--muted)">No jobs match the current filters.</div></td></tr>';
            $('#gInfo').textContent = 'Showing 0 to 0 of 0 entries';
            $('#pager').innerHTML = '';
            return;
        }

        const html = rows.map(j => {
            const isExp = S.expanded.has(String(j.tc));
            const meta = getStatusMeta(j.jobStatus);
            const docsCount = j.docCount || 0;
            const bdtVal = j.totalBdtValue || j.bdt || ((j.invoiceValue || j.lcValue || 0) * (j.bdtRate || 1));
            const curVal = j.invoiceValue || j.lcValue || 0;
            const curName = j.currencyName || 'USD';

            const mainRow = `
                <tr class="job-row ${S.selected === String(j.tc) ? 'sel' : ''}" data-tc="${j.tc}" data-jobno="${esc(j.jobNo)}">
                    <td style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">
                        <div style="display:flex;align-items:center;gap:4px;white-space:nowrap;overflow:hidden;min-width:0;">
                            <button class="exp" data-act="exp" type="button" title="Details">${isExp ? '−' : '+'}</button>
                            <a class="jn" data-act="edit" style="white-space:nowrap;word-break:keep-all;overflow:hidden;text-overflow:ellipsis;">${esc(j.jobNo)}</a>
                        </div>
                        <div class="sub" style="padding-left:26px;margin-top:2px;white-space:nowrap;">${esc(j.jobDateFormatted || '')}</div>
                    </td>
                    <td style="overflow:hidden;">
                        <b class="clamp2" style="line-height:1.25;" title="${esc(j.customerName || '—')}">${esc(j.customerName || '—')}</b>
                        <div class="sub clamp2" style="margin-top:2px;" title="${esc(j.customerAddress || '')}">${esc(j.customerAddress || '')}</div>
                    </td>
                    <td class="c-mode" style="white-space:nowrap;text-align:center;vertical-align:middle;"><span class="badge" style="white-space:nowrap;padding:2px 7px;font-size:11.5px;">${esc(j.shipmentMode || '—')}</span></td>
                    <td class="c-port" style="overflow:hidden;white-space:nowrap;">
                        <div style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${esc(j.portName || '—')}</div>
                        <div class="sub" style="white-space:nowrap;overflow:hidden;text-overflow:ellipsis;">${esc(j.portType || '')}</div>
                    </td>
                    <td class="c-val" style="white-space:nowrap;">
                        <b>${fmtN(bdtVal)}</b>
                        <div class="sub">${esc(curName)} ${fmtN(curVal)}</div>
                    </td>
                    <td class="c-docs" style="text-align:center;vertical-align:middle;white-space:nowrap;"><span class="badge" style="cursor:pointer;padding:2px 6px;font-size:11px;" data-act="docs" title="View documents"><i class="fa-solid fa-file-lines" style="margin-right:3px;"></i>${docsCount}</span></td>
                    <td class="c-status" style="white-space:nowrap;text-align:center;vertical-align:middle;">
                        <span class="pill" style="background:${meta.c};white-space:nowrap;display:inline-block;padding:2px 8px;font-size:11px;">${esc(j.jobStatus || meta.n)}</span>
                        <div class="prog" style="max-width:85px;height:4px;margin:3px auto 0 auto;"><i style="width:${meta.p}%;background:${meta.c}"></i></div>
                    </td>
                    <td class="c-actions" style="white-space:nowrap;overflow:visible;text-align:center;vertical-align:middle;">
                        <div class="acts" style="display:flex;gap:4px;align-items:center;justify-content:center;margin:0 auto;white-space:nowrap;flex-wrap:nowrap;">
                            <button class="iconb" data-act="edit" title="Edit Job" type="button"><i class="fa-solid fa-pen-to-square"></i></button>
                            <button class="iconb" data-act="docs" title="Manage Documents" type="button"><i class="fa-solid fa-file-lines"></i></button>
                            <button class="iconb d" data-act="del" title="Delete Job" type="button"><i class="fa-solid fa-trash-can"></i></button>
                        </div>
                    </td>
                </tr>
            `;

            const detailRow = isExp ? buildDetailRowHtml(j) : '';

            return mainRow + detailRow;
        }).join('');

        tbody.innerHTML = html;
        ensureResponsiveGrid();

        // Info footer
        const start = total === 0 ? 0 : (S.page - 1) * S.size + 1;
        const end = total === 0 ? 0 : Math.min(S.page * S.size, total);
        $('#gInfo').textContent = `Showing ${start} to ${end} of ${total} entries`;

        // Pager
        const pages = Math.ceil(total / S.size) || 1;
        const pg = [];
        const addP = (lbl, p, dis, on) => pg.push(`<button ${dis ? 'disabled' : ''} class="${on ? 'on' : ''}" data-p="${p}" type="button">${lbl}</button>`);
        addP('«', 1, S.page === 1);
        addP('‹', S.page - 1, S.page === 1);
        for (let p = Math.max(1, S.page - 2); p <= Math.min(pages, S.page + 2); p++) {
            addP(p, p, false, p === S.page);
        }
        addP('›', S.page + 1, S.page >= pages);
        addP('»', pages, S.page >= pages);
        $('#pager').innerHTML = pg.join('');

        // Wire click actions on grid
        tbody.onclick = async e => {
            const tr = e.target.closest('tr.job-row');
            if (!tr) return;
            const tc = tr.dataset.tc;
            const jobNo = tr.dataset.jobno;
            const act = e.target.closest('[data-act]')?.dataset.act;

            S.selected = tc;

            if (act === 'exp') {
                e.preventDefault();
                e.stopPropagation();
                const expBtn = tr.querySelector('.exp');
                const nextTr = tr.nextElementSibling;
                const hasDetail = nextTr && nextTr.classList.contains('detail');

                if (S.expanded.has(String(tc)) || hasDetail) {
                    S.expanded.delete(String(tc));
                    if (hasDetail) nextTr.remove();
                    if (expBtn) expBtn.textContent = '+';
                } else {
                    S.expanded.add(String(tc));
                    const j = (lastGridRows || []).find(x => String(x.tc) === String(tc));
                    if (j) {
                        tr.insertAdjacentHTML('afterend', buildDetailRowHtml(j));
                        if (expBtn) expBtn.textContent = '−';
                    }
                }
                return;
            } else if (act === 'edit') {
                e.preventDefault();
                openJob(tc);
            } else if (act === 'docs') {
                e.preventDefault();
                gotoDocs(jobNo);
            } else if (act === 'del') {
                e.preventDefault();
                deleteJob(tc, jobNo);
            }
        };
    }

    let pendingDeleteTc = null;
    let pendingDeleteJobNo = null;

    function deleteJob(tc, jobNo) {
        pendingDeleteTc = tc;
        pendingDeleteJobNo = jobNo;
        const modalEl = document.getElementById('sepdoc-delete-modal');
        if (modalEl) {
            const descEl = modalEl.querySelector('.title');
            if (descEl) {
                descEl.textContent = `Are you sure you want to delete job ${jobNo}? This process cannot be undone.`;
            }
            if (window.bootstrap && bootstrap.Modal) {
                const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
                modal.show();
            } else if (window.$) {
                $('#sepdoc-delete-modal').modal('show');
            }
        }
    }

    document.addEventListener('click', async function (e) {
        const confirmBtn = e.target.closest('.js-sepdoc-delete');
        if (!confirmBtn || pendingDeleteTc == null) return;

        const tc = pendingDeleteTc;
        const jobNo = pendingDeleteJobNo;
        pendingDeleteTc = null;
        pendingDeleteJobNo = null;

        const modalEl = document.getElementById('sepdoc-delete-modal');
        if (modalEl) {
            if (window.bootstrap && bootstrap.Modal) {
                const modal = bootstrap.Modal.getInstance(modalEl);
                if (modal) modal.hide();
            } else if (window.$) {
                $('#sepdoc-delete-modal').modal('hide');
            }
        }

        try {
            const token = getAntiForgeryToken();
            const res = await fetch('/SepDocUpdate/DeleteJobs', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': token
                },
                body: JSON.stringify({ ids: [tc] })
            });
            const data = await res.json();
            if (data.success) {
                toast(`Job ${jobNo} deleted successfully`);
                refreshAll();
            } else {
                toast(data.message || 'Failed to delete job', 1);
            }
        } catch (err) {
            console.error('Delete error', err);
            toast('Network error deleting job', 1);
        }
    });

    /* =====================================================================
       JOB MODAL (CREATE & EDIT)
       ===================================================================== */
    function getFormDate(id) {
        const el = document.getElementById(id);
        if (!el) return '';
        const fp = (window.jQuery ? window.jQuery(el).data('customFpInstance') : null) || el._flatpickr;
        if (fp && fp.selectedDates && fp.selectedDates.length > 0) {
            const d = fp.selectedDates[0];
            const y = d.getFullYear();
            const m = ('0' + (d.getMonth() + 1)).slice(-2);
            const day = ('0' + d.getDate()).slice(-2);
            return `${y}-${m}-${day}`;
        }
        let val = (el.value || '').trim();
        if (!val) {
            const alt = el.nextElementSibling && el.nextElementSibling.classList.contains('flatpickr-alt-input') ? el.nextElementSibling : null;
            if (alt && alt.value) val = alt.value.trim();
        }
        if (!val) return '';
        const dmy = val.match(/^(\d{1,2})[\/\-](\d{1,2})[\/\-](\d{4})/);
        if (dmy) {
            return `${dmy[3]}-${('0' + dmy[2]).slice(-2)}-${('0' + dmy[1]).slice(-2)}`;
        }
        if (val.includes('T')) return val.split('T')[0];
        return val;
    }

    function setFormDate(id, val) {
        const selector = '#' + id;
        if (!val) {
            if (window.setDate) window.setDate(selector, '');
            else {
                const el = document.getElementById(id);
                if (el) el.value = '';
            }
            return;
        }
        if (window.setDate) {
            window.setDate(selector, val);
        } else {
            const el = document.getElementById(id);
            if (el) el.value = toIso(val);
        }
    }

    function getFormDropdown(id) {
        const el = document.getElementById(id);
        if (!el) return '';
        return (el.value || '').trim();
    }

    function setFormDropdown(id, val, text) {
        const sel = document.getElementById(id);
        if (!sel) return;
        sel.value = val != null ? String(val) : '';
        if (!text && val != null && val !== '') {
            const opt = Array.from(sel.options).find(o => o.value == val);
            text = opt ? opt.textContent.trim() : '';
        }
        if (typeof window.setCustomDropdownValue === 'function') {
            window.setCustomDropdownValue(id, val != null ? String(val) : '', text || '');
        } else if (window.jQuery) {
            window.jQuery(sel).val(val != null ? String(val) : '').trigger('change');
        } else {
            sel.dispatchEvent(new Event('change'));
        }
    }

    function initModalWidgets() {
        if (typeof window.initCustomDropdowns === 'function') {
            window.initCustomDropdowns('#jobOverlay', false);
        }
        if (window.custom_Datepicker && typeof window.custom_Datepicker.initAll === 'function') {
            window.custom_Datepicker.initAll('#jobOverlay input.custom-datepicker:not(.flatpickr-alt-input):not([type="hidden"])');
        }
    }

    function setStep(idx) {
        currentStep = Math.max(0, Math.min(STEPS_COUNT - 1, idx));
        $$('.step').forEach(el => el.classList.toggle('hidden', +el.dataset.step !== currentStep));
        $$('.stp').forEach(el => el.classList.toggle('on', +el.dataset.s === currentStep));

        const prevBtn = $('#mPrev');
        const nextBtn = $('#mNext');
        if (prevBtn) prevBtn.disabled = (currentStep === 0);
        if (nextBtn) nextBtn.classList.toggle('hidden', currentStep === STEPS_COUNT - 1);

        const stepEl = $(`.step[data-step="${currentStep}"]`);
        if (stepEl) {
            const firstInput = stepEl.querySelector('input:not([readonly]):not([type=checkbox]):not([type=hidden]), select, textarea, .custom-dd-input');
            if (firstInput) firstInput.focus();
        }
    }

    function wireModalEvents() {
        const overlay = $('#jobOverlay');
        const closeBtn = $('#mClose');
        const prevBtn = $('#mPrev');
        const nextBtn = $('#mNext');
        const saveBtn = $('#mSave');
        const saveNewBtn = $('#mSaveNew');
        const clearBtn = $('#mClear');
        const stepsWrap = $('#steps');

        if (closeBtn) closeBtn.addEventListener('click', closeJob);
        if (prevBtn) prevBtn.addEventListener('click', () => setStep(currentStep - 1));
        if (nextBtn) nextBtn.addEventListener('click', () => setStep(currentStep + 1));
        if (saveBtn) saveBtn.addEventListener('click', () => saveJob(false));
        if (saveNewBtn) saveNewBtn.addEventListener('click', () => saveJob(true));

        if (clearBtn) {
            clearBtn.addEventListener('click', () => {
                if (confirm('Clear form fields?')) {
                    const tc = $('#f_tc').value;
                    resetForm();
                    $('#f_tc').value = tc;
                    setStep(0);
                }
            });
        }

        if (stepsWrap) {
            stepsWrap.addEventListener('click', e => {
                const s = e.target.closest('.stp');
                if (s && s.dataset.s != null) setStep(+s.dataset.s);
            });
        }

        if (overlay) {
            overlay.addEventListener('mousedown', e => {
                if (e.target === overlay) closeJob();
            });
        }

        // Auto dropup for dropdowns near the bottom of viewport
        if (window.jQuery) {
            window.jQuery(document).off('click.dddropup focusin.dddropup', '.modal-card .custom-dd-wrapper')
                .on('click.dddropup focusin.dddropup', '.modal-card .custom-dd-wrapper', function () {
                    const rect = this.getBoundingClientRect();
                    const spaceBelow = window.innerHeight - rect.bottom;
                    if (spaceBelow < 250 && rect.top > 250) {
                        this.classList.add('dd-dropup');
                    } else {
                        this.classList.remove('dd-dropup');
                    }
                });
        }

        // BDT Calculation
        const calcBdt = () => {
            const val = parseFloat($('#f_invValue')?.value) || 0;
            const rate = parseFloat($('#f_rate')?.value) || 0;
            const bdtEl = $('#f_bdt');
            if (bdtEl) {
                if (val && rate) {
                    const total = val * rate;
                    bdtEl.dataset.fullValue = total.toString();
                    bdtEl.value = total.toFixed(2);
                } else {
                    bdtEl.dataset.fullValue = '';
                    bdtEl.value = '';
                }
            }
        };

        $('#f_invValue')?.addEventListener('input', calcBdt);
        $('#f_rate')?.addEventListener('input', calcBdt);
        $('#f_bdt')?.addEventListener('input', e => {
            e.target.dataset.fullValue = e.target.value;
        });
        $('#f_bdt')?.addEventListener('blur', e => {
            const v = parseFloat(e.target.value);
            if (!isNaN(v)) {
                e.target.value = v.toFixed(2);
            }
        });

        $('#f_invCur')?.addEventListener('change', e => {
            if (e.target.value === 'BDT' || e.target.value === '001') {
                if ($('#f_rate')) $('#f_rate').value = 1;
            }
            calcBdt();
        });

        $('#f_lcValue')?.addEventListener('input', e => {
            const invVal = $('#f_invValue');
            if (invVal && !invVal.value) {
                invVal.value = e.target.value;
                calcBdt();
            }
        });

        $('#f_lcCur')?.addEventListener('change', e => {
            const invCur = $('#f_invCur');
            if (invCur && !invCur.value) {
                setFormDropdown('f_invCur', e.target.value);
            }
        });

        // Customer change -> fetch address and delivery addresses
        const loadCustomerInfo = async (custId) => {
            if (!custId) {
                if ($('#f_address')) $('#f_address').value = '';
                const delivSelect = $('#f_delivery');
                if (delivSelect) {
                    delivSelect.innerHTML = '<option value="">Select Delivery Address</option>';
                    if (window.reinitCustomDropdownById) window.reinitCustomDropdownById('f_delivery');
                    setFormDropdown('f_delivery', '', '');
                }
                return;
            }
            try {
                const res = await fetch(`/SepDocUpdate/CustomerInfo?customerId=${encodeURIComponent(custId)}`);
                if (!res.ok) return;
                const json = await res.json();
                const info = json.data?.customerInfo || json.data || {};
                const delivs = info.delivaryAddress || json.data?.delivaryAddress || [];

                if ($('#f_address')) {
                    $('#f_address').value = info.customerAddress || info.CustomerAddress || '';
                }

                const delivSelect = $('#f_delivery');
                if (delivSelect) {
                    delivSelect.innerHTML = '<option value="">Select Delivery Address</option>' +
                        delivs.map(d => {
                            const id = d.delivaryId ?? d.DelivaryId ?? '';
                            const addr = d.delivaryAddress ?? d.DelivaryAddress ?? '';
                            return `<option value="${esc(id)}">${esc(addr)}</option>`;
                        }).join('');

                    if (window.reinitCustomDropdownById) {
                        window.reinitCustomDropdownById('f_delivery');
                    }

                    if (delivs.length > 0) {
                        const firstId = delivs[0].delivaryId ?? delivs[0].DelivaryId ?? '';
                        const firstAddr = delivs[0].delivaryAddress ?? delivs[0].DelivaryAddress ?? '';
                        setFormDropdown('f_delivery', firstId, firstAddr);
                    } else {
                        setFormDropdown('f_delivery', '', '');
                    }
                }

                const importerInput = $('#f_importer');
                if (importerInput && !importerInput.value && (info.customerName || info.CustomerName)) {
                    importerInput.value = info.customerName || info.CustomerName;
                }

                await tryGenerateJobNo();
            } catch (err) {
                console.error('Error fetching customer info', err);
            }
        };

        const tryGenerateJobNo = async () => {
            const tc = $('#f_tc')?.value;
            const isCustom = $('#f_custom')?.checked;
            if (tc && tc !== '0') return;
            if (isCustom) return;

            const modeId = getFormDropdown('f_mode');
            const custId = getFormDropdown('f_customer');
            if (!modeId || !custId) return;

            try {
                const res = await fetch(`/SepDocUpdate/GenerateJobNo?shipmentModeId=${encodeURIComponent(modeId)}&customerId=${encodeURIComponent(custId)}`);
                if (res.ok) {
                    const newJobNo = await res.json();
                    if (newJobNo) {
                        if ($('#f_jobNo')) $('#f_jobNo').value = newJobNo;
                        if ($('#mJobNo')) $('#mJobNo').textContent = newJobNo;
                    }
                }
            } catch (err) {
                console.error('Error generating job no', err);
            }
        };

        const onCustomerChange = () => {
            const custId = getFormDropdown('f_customer') || $('#f_customer')?.value || '';
            loadCustomerInfo(custId);
        };
        if (window.jQuery) {
            window.jQuery(document).off('change.customer', '#f_customer').on('change.customer', '#f_customer', onCustomerChange);
        }
        $('#f_customer')?.addEventListener('change', onCustomerChange);

        // Shipment Mode change -> generate Job No if creating new
        const onModeChange = async () => {
            await tryGenerateJobNo();
        };
        if (window.jQuery) {
            window.jQuery(document).off('change.mode', '#f_mode').on('change.mode', '#f_mode', onModeChange);
        }
        $('#f_mode')?.addEventListener('change', onModeChange);

        // Custom job no toggle
        $('#f_custom')?.addEventListener('change', e => {
            const jobNoInput = $('#f_jobNo');
            if (jobNoInput) {
                jobNoInput.readOnly = !e.target.checked;
                if (e.target.checked) {
                    jobNoInput.focus();
                } else {
                    tryGenerateJobNo();
                }
            }
        });

        // Keyboard navigation inside modal
        $('#mBody')?.addEventListener('keydown', e => {
            if (e.key !== 'Enter' || e.target.tagName === 'TEXTAREA' || e.target.type === 'button') return;
            e.preventDefault();
            const inputs = $$('.step:not(.hidden) input:not([readonly]), .step:not(.hidden) select, .step:not(.hidden) textarea, .step:not(.hidden) .custom-dd-input');
            const idx = inputs.indexOf(e.target);
            if (idx >= 0 && idx < inputs.length - 1) {
                inputs[idx + 1].focus();
            } else if (currentStep < STEPS_COUNT - 1) {
                setStep(currentStep + 1);
            } else {
                $('#mSave')?.focus();
            }
        });
    }

    function resetForm() {
        $$('#mBody input[type="text"]:not(#f_jobNo), #mBody input[type="number"], #mBody textarea').forEach(el => el.value = '');
        $$('#mBody input[type="checkbox"]').forEach(el => el.checked = false);
        if (typeof window.clearAllCustomDropdowns === 'function') {
            window.clearAllCustomDropdowns('#mBody');
        } else if (window.jQuery) {
            window.jQuery('#mBody select').val('').trigger('change');
        } else {
            $$('#mBody select').forEach(el => { el.value = ''; el.dispatchEvent(new Event('change')); });
        }
        const delivSelect = document.getElementById('f_delivery');
        if (delivSelect) {
            delivSelect.innerHTML = '<option value="">Select Delivery Address</option>';
            if (window.reinitCustomDropdownById) window.reinitCustomDropdownById('f_delivery');
            setFormDropdown('f_delivery', '', '');
        }
        $$('#mBody input.custom-datepicker').forEach(el => {
            setFormDate(el.id, '');
        });
        $('#f_tc').value = '0';
        setFormDate('f_jobDate', new Date());
        setFormDropdown('f_status', 'Pending', 'Pending');
        setFormDropdown('f_receiptable', 'No', 'No');
        if ($('#f_jobNo')) $('#f_jobNo').readOnly = true;
        if ($('#mJobNo')) $('#mJobNo').textContent = '—';
        $$('#mBody .fld').forEach(e => e.classList.remove('err'));
        $$('.stp').forEach(e => e.classList.remove('bad'));
    }

    async function openJob(tc) {
        $('#jobOverlay').classList.remove('hidden');
        initModalWidgets();
        const isEdit = !!tc && tc !== '0';
        $('#mTitle').textContent = isEdit ? 'Edit Job' : 'New Job Entry';

        if (isEdit) {
            try {
                const res = await fetch(`/SepDocUpdate/GetJobDetail?tc=${encodeURIComponent(tc)}`);
                if (res.ok) {
                    const data = await res.json();
                    populateForm(data);
                } else {
                    toast('Failed to load job details', 1);
                }
            } catch (err) {
                console.error('Error fetching job', err);
                toast('Network error loading job', 1);
            }
        } else {
            resetForm();
            if ($('#f_jobNo')) {
                $('#f_jobNo').value = '';
                $('#f_jobNo').placeholder = 'Auto generated upon mode & customer select';
            }
            if ($('#mJobNo')) $('#mJobNo').textContent = 'New Job';
        }

        setStep(0);
    }

    function closeJob() {
        $('#jobOverlay').classList.add('hidden');
    }

    function populateForm(d) {
        $('#f_tc').value = d.tc || 0;
        setFormDropdown('f_mode', d.shipmentModeId || '');
        $('#f_custom').checked = (d.isCustomJobNo === '1' || d.isCustomJobNo === 'true' || d.isCustomJobNo === true);
        $('#f_jobNo').value = d.jobNo || '';
        $('#f_jobNo').readOnly = !$('#f_custom').checked;
        $('#mJobNo').textContent = d.jobNo || '—';
        setFormDate('f_jobDate', d.date);
        setFormDropdown('f_branch', d.branchCode || d.branch || '');
        setFormDropdown('f_customer', d.customerId || '');
        setFormDropdown('f_status', d.shipmentStatus || d.jobStatus || 'Pending');
        $('#f_address').value = d.customerAddress || '';

        // If delivery locations exist, fetch and populate
        if (d.customerId) {
            fetch(`/SepDocUpdate/CustomerInfo?customerId=${encodeURIComponent(d.customerId)}`)
                .then(r => r.json())
                .then(json => {
                    const info = json.data?.customerInfo || json.data || {};
                    const delivs = info.delivaryAddress || json.data?.delivaryAddress || [];
                    const delivSelect = $('#f_delivery');
                    if (delivSelect) {
                        delivSelect.innerHTML = '<option value="">Select Delivery Address</option>' +
                            delivs.map(del => {
                                const id = del.delivaryId ?? del.DelivaryId ?? '';
                                const addr = del.delivaryAddress ?? del.DelivaryAddress ?? '';
                                return `<option value="${esc(id)}">${esc(addr)}</option>`;
                            }).join('');
                        if (window.reinitCustomDropdownById) window.reinitCustomDropdownById('f_delivery');
                        if (d.deliveryLocationCode) {
                            setFormDropdown('f_delivery', d.deliveryLocationCode);
                        }
                    }
                })
                .catch(e => console.error(e));
        }

        setFormDropdown('f_portName', d.portNameId || '');
        setFormDropdown('f_portType', d.portType || d.portId || '');
        setFormDate('f_docRecv', d.docReceivedDate);
        $('#f_rotNo').value = d.vesselRottNo || d.rotNo || '';
        $('#f_lcNo').value = d.lcNo || '';
        setFormDate('f_lcDate', d.lcDate);
        $('#f_lcValue').value = d.lcValue || '';
        setFormDropdown('f_lcCur', d.currencyId || '');
        $('#f_bbNo').value = d.beNo || d.bbNo || '';
        setFormDate('f_bbDate', d.beDate || d.bbDate);
        $('#f_ipNo').value = d.ipNo || '';
        setFormDate('f_ipDate', d.ipDate);
        $('#f_importer').value = d.importerID || d.customerID_Importer || '';
        setFormDate('f_rotDate', d.rotDate);

        $('#f_invNo').value = d.invoiceNo || '';
        setFormDate('f_invDate', d.invoiceDate);
        $('#f_invValue').value = d.invoiceValue || '';
        setFormDropdown('f_invCur', d.invoiceCurrencyID || '');
        $('#f_rate').value = d.assessableRate || d.bdtRate || '';
        const bdtVal = parseFloat(d.assessableValue);
        const bdtEl = $('#f_bdt');
        if (bdtEl) {
            if (!isNaN(bdtVal) && d.assessableValue != null) {
                bdtEl.dataset.fullValue = d.assessableValue.toString();
                bdtEl.value = bdtVal.toFixed(2);
            } else {
                bdtEl.dataset.fullValue = '';
                bdtEl.value = '';
            }
        }
        $('#f_blNo').value = d.blNo || d.billNo || '';
        setFormDate('f_blDate', d.blDate);
        $('#f_containerNo').value = d.containerNo || '';
        setFormDropdown('f_containerSize', d.containerSize || '');
        $('#f_material').value = d.materialDescription || '';
        $('#f_qty').value = d.quntity1 || '';
        setFormDropdown('f_qtyUnit', d.unit1 || '');
        $('#f_weight').value = d.quntity2 || '';
        setFormDropdown('f_weightUnit', d.unit2 || '');

        $('#f_fwdr').value = d.fwdR_ShippingAgent || '';
        setFormDate('f_eta', d.etactgport || d.eta);
        setFormDate('f_dueDate', d.estimatedDeliveryDate);
        $('#f_vessel').value = d.vesselName || '';
        setFormDropdown('f_loadPlace', d.placeOfLoadingID || '');
        setFormDate('f_etd', d.etdDate);
        setFormDate('f_docBank', d.docsBankSignDate);
        $('#f_rrNo').value = d.rNo || '';
        setFormDate('f_actualDelivery', d.actualDeliveryDate);
        setFormDropdown('f_shed', d.shedYardID || '');
        $('#f_hawb').value = d.hawb || d.mawb || '';
        $('#f_assessNo').value = d.assessmentNo || '';
        $('#f_riNo').value = d.clientStationwiseSLNo || '';
        setFormDropdown('f_freight', d.freightCharge || '');
        $('#f_term').value = d.term || '';
        setFormDropdown('f_receiptable', d.isReceiptableExpense || 'No');
        $('#f_remarks').value = d.remarks || '';
    }

    function validateJobForm() {
        let firstBad = -1;
        $$('#mBody .fld').forEach(e => e.classList.remove('err'));
        $$('.stp').forEach(e => e.classList.remove('bad'));

        const requiredFields = [
            { id: 'f_mode', step: 0, name: 'Shipment Mode', isDropdown: true },
            { id: 'f_jobDate', step: 0, name: 'Job Date', isDate: true },
            { id: 'f_branch', step: 0, name: 'Branch', isDropdown: true },
            { id: 'f_customer', step: 0, name: 'Customer', isDropdown: true },
            { id: 'f_delivery', step: 0, name: 'Delivery Address', isDropdown: true },
            { id: 'f_portName', step: 1, name: 'Port Name', isDropdown: true }
        ];

        requiredFields.forEach(f => {
            let val = '';
            if (f.isDate) val = getFormDate(f.id);
            else if (f.isDropdown) val = getFormDropdown(f.id);
            else {
                const el = $('#' + f.id);
                val = el ? el.value.trim() : '';
            }

            if (!val) {
                const el = $('#' + f.id);
                const fld = el ? el.closest('.fld') : null;
                if (fld) fld.classList.add('err');
                const stp = $$('.stp')[f.step];
                if (stp) stp.classList.add('bad');
                if (firstBad < 0 || f.step < firstBad) firstBad = f.step;
            }
        });

        if (firstBad >= 0) {
            setStep(firstBad);
            const badInput = $('.step:not(.hidden) .err input, .step:not(.hidden) .err select, .step:not(.hidden) .err .custom-dd-input');
            if (badInput) badInput.focus();
            toast('Please fill all required (*) fields', 1);
            return false;
        }

        return true;
    }

    async function saveJob(andNew) {
        if (!validateJobForm()) return;

        const tc = parseFloat($('#f_tc')?.value) || 0;
        const formData = new FormData();

        formData.append('Tc', tc);
        formData.append('JobNo', $('#f_jobNo')?.value.trim() || '');
        formData.append('IsCustomJobNo', $('#f_custom')?.checked ? '1' : '0');
        formData.append('Date', getFormDate('f_jobDate'));
        formData.append('ShipmentModeId', getFormDropdown('f_mode'));
        formData.append('BranchCode', getFormDropdown('f_branch'));
        formData.append('CustomerId', getFormDropdown('f_customer'));
        formData.append('JobStatus', getFormDropdown('f_status') || 'Pending');
        formData.append('ShipmentStatus', getFormDropdown('f_status') || 'Pending');
        formData.append('CustomerAddress', $('#f_address')?.value || '');
        formData.append('DeliveryLocationCode', getFormDropdown('f_delivery'));

        formData.append('PortNameId', getFormDropdown('f_portName'));
        formData.append('PortType', getFormDropdown('f_portType'));
        formData.append('DocReceivedDate', getFormDate('f_docRecv'));
        formData.append('VesselRottNo', $('#f_rotNo')?.value || '');
        formData.append('LCNo', $('#f_lcNo')?.value || '');
        formData.append('LCDate', getFormDate('f_lcDate'));
        formData.append('LCValue', $('#f_lcValue')?.value || '');
        formData.append('CurrencyId', getFormDropdown('f_lcCur'));
        formData.append('BENo', $('#f_bbNo')?.value || '');
        formData.append('BEDate', getFormDate('f_bbDate'));
        formData.append('IPNo', $('#f_ipNo')?.value || '');
        formData.append('IPDate', getFormDate('f_ipDate'));
        formData.append('ImporterID', $('#f_importer')?.value || '');
        formData.append('RotDate', getFormDate('f_rotDate'));

        formData.append('InvoiceNo', $('#f_invNo')?.value || '');
        formData.append('InvoiceDate', getFormDate('f_invDate'));
        formData.append('InvoiceValue', $('#f_invValue')?.value || '');
        formData.append('InvoiceCurrencyID', getFormDropdown('f_invCur'));
        formData.append('AssessableRate', $('#f_rate')?.value || '');
        formData.append('BDTRate', $('#f_rate')?.value || '');
        formData.append('AssessableValue', $('#f_bdt')?.dataset?.fullValue || $('#f_bdt')?.value || '');
        formData.append('BLNo', $('#f_blNo')?.value || '');
        formData.append('BLDate', getFormDate('f_blDate'));
        formData.append('ContainerNo', $('#f_containerNo')?.value || '');
        formData.append('ContainerSize', getFormDropdown('f_containerSize'));
        formData.append('MaterialDescription', $('#f_material')?.value || '');
        formData.append('Quntity1', $('#f_qty')?.value || '');
        formData.append('Unit1', getFormDropdown('f_qtyUnit'));
        formData.append('Quntity2', $('#f_weight')?.value || '');
        formData.append('Unit2', getFormDropdown('f_weightUnit'));

        formData.append('FWDR_ShippingAgent', $('#f_fwdr')?.value || '');
        formData.append('ETACTGPORT', getFormDate('f_eta'));
        formData.append('EstimatedDeliveryDate', getFormDate('f_dueDate'));
        formData.append('VesselName', $('#f_vessel')?.value || '');
        formData.append('PlaceOfLoadingID', getFormDropdown('f_loadPlace'));
        formData.append('ETDDate', getFormDate('f_etd'));
        formData.append('DocsBankSignDate', getFormDate('f_docBank'));
        formData.append('RNo', $('#f_rrNo')?.value || '');
        formData.append('ActualDeliveryDate', getFormDate('f_actualDelivery'));
        formData.append('ShedYardID', getFormDropdown('f_shed'));
        formData.append('HAWB', $('#f_hawb')?.value || '');
        formData.append('AssessmentNo', $('#f_assessNo')?.value || '');
        formData.append('ClientStationwiseSLNo', $('#f_riNo')?.value || '');
        formData.append('FreightCharge', getFormDropdown('f_freight'));
        formData.append('Term', $('#f_term')?.value || '');
        formData.append('IsReceiptableExpense', getFormDropdown('f_receiptable') || 'No');
        formData.append('Remarks', $('#f_remarks')?.value || '');

        const token = getAntiForgeryToken();
        try {
            const res = await fetch('/SepDocUpdate/Save', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token },
                body: formData
            });
            const data = await res.json();
            if (data.success) {
                toast(data.message || 'Job saved successfully');
                refreshAll();
                if (andNew) {
                    openJob('');
                } else {
                    closeJob();
                }
            } else {
                toast(data.message || 'Save failed', 1);
            }
        } catch (err) {
            console.error('Save error', err);
            toast('Network error during save', 1);
        }
    }

    /* =====================================================================
       DOCUMENT UPLOAD INFO (TAB 2)
       ===================================================================== */
    let dJobNo = null;
    let dEditDocCode = null;
    let dFileObj = null;
    let jobDocuments = [];

    function viewCurrentFile() {
        if (dFileObj) {
            const objUrl = URL.createObjectURL(dFileObj);
            previewFile(objUrl, dFileObj.name);
        } else if (dEditDocCode) {
            const doc = jobDocuments.find(d => (d.docCode || d.DocCode) === dEditDocCode);
            const path = doc ? (doc.filePath || doc.FilePath) : null;
            const name = doc ? (doc.documentType || doc.DocumentType || doc.fileName || doc.DocumentName) : null;
            if (path) {
                previewFile(path, name);
            } else {
                toast('No file path available for this document', 1);
            }
        } else {
            toast('No file chosen to preview', 1);
        }
    }

    function wireDocTabEvents() {
        const dJobSelect = $('#dJob');
        const drop = $('#drop');
        const dFileInput = $('#dFile');
        const dSaveBtn = $('#dSave');
        const dDeleteBtn = $('#dDelete');
        const dClearBtn = $('#dClear');
        const dInfieldViewBtn = $('#dInfieldViewBtn');
        const dInfieldChangeBtn = $('#dInfieldChangeBtn');
        const dAllCheck = $('#dAll');

        if (dJobSelect) {
            const handleJobChange = () => {
                dJobNo = dJobSelect.value || null;
                dEditDocCode = null;
                dFileObj = null;
                try {
                    if (dJobNo) localStorage.setItem('sepdoc_active_job', dJobNo);
                    else localStorage.removeItem('sepdoc_active_job');
                } catch (e) { }
                if (drop) drop.classList.remove('has-file');
                if ($('#fname')) $('#fname').textContent = 'No file chosen';
                if ($('#dFileStatus')) $('#dFileStatus').textContent = '';
                loadJobDocs();
            };
            dJobSelect.addEventListener('change', handleJobChange);
            if (window.jQuery) {
                window.jQuery(dJobSelect).on('change', handleJobChange);
            }
        }

        if (drop && dFileInput) {
            drop.addEventListener('click', e => {
                if (e.target.closest('#dropGlassOverlay')) return;
                dFileInput.click();
            });
            dFileInput.addEventListener('change', e => pickFile(e.target.files[0]));

            ['dragover', 'dragenter'].forEach(ev => {
                drop.addEventListener(ev, e => {
                    e.preventDefault();
                    drop.classList.add('over');
                });
            });

            ['dragleave', 'drop'].forEach(ev => {
                drop.addEventListener(ev, e => {
                    e.preventDefault();
                    drop.classList.remove('over');
                });
            });

            drop.addEventListener('drop', e => {
                e.preventDefault();
                drop.classList.remove('over');
                if (e.dataTransfer && e.dataTransfer.files && e.dataTransfer.files[0]) {
                    pickFile(e.dataTransfer.files[0]);
                }
            });
        }

        if (dInfieldViewBtn) {
            dInfieldViewBtn.addEventListener('click', e => {
                e.stopPropagation();
                viewCurrentFile();
            });
        }

        if (dInfieldChangeBtn) {
            dInfieldChangeBtn.addEventListener('click', e => {
                e.stopPropagation();
                if (dFileInput) dFileInput.click();
            });
        }

        if (dClearBtn) {
            dClearBtn.addEventListener('click', () => {
                dEditDocCode = null;
                dFileObj = null;
                if (dFileInput) dFileInput.value = '';
                if ($('#dName')) $('#dName').value = '';
                if ($('#dDesc')) $('#dDesc').value = '';
                if ($('#fname')) $('#fname').textContent = 'No file chosen';
                if ($('#dFileStatus')) $('#dFileStatus').textContent = '';
                if (drop) drop.classList.remove('has-file');
                if ($('#dEntry')) $('#dEntry').innerHTML = '<i class="fa-regular fa-clock" style="margin-right:4px"></i> Entry Date: —';
                if ($('#dMod')) $('#dMod').innerHTML = '<i class="fa-solid fa-pen-nib" style="margin-right:4px"></i> Last Modify Date: —';
                renderDocTable();
            });
        }

        if (dSaveBtn) dSaveBtn.addEventListener('click', saveDocument);
        if (dDeleteBtn) dDeleteBtn.addEventListener('click', deleteDocuments);

        if (dAllCheck) {
            dAllCheck.addEventListener('change', e => {
                $$('.dchk').forEach(c => c.checked = e.target.checked);
            });
        }

        const dBody = $('#dBody');
        if (dBody) {
            dBody.addEventListener('click', e => {
                const editLink = e.target.closest('[data-edit]');
                const openLink = e.target.closest('[data-open]');

                if (editLink) {
                    const docCode = editLink.dataset.edit;
                    loadDocIntoForm(docCode);
                }

                if (openLink) {
                    const docCode = openLink.dataset.open;
                    const doc = jobDocuments.find(d => (d.docCode || d.DocCode) === docCode);
                    if (doc) {
                        const path = doc.filePath || doc.FilePath;
                        const name = doc.documentType || doc.DocumentType || doc.fileName || doc.DocumentName;
                        if (path) previewFile(path, name);
                        else toast('Document file path not available', 1);
                    }
                }
            });
        }
    }

    function pickFile(file) {
        if (!file) return;
        if (file.size > 15 * 1024 * 1024) {
            toast('File exceeds maximum size of 15 MB', 1);
            return;
        }
        dFileObj = file;
        const fname = $('#fname');
        const fstatus = $('#dFileStatus');
        const drop = $('#drop');

        if (fname) fname.textContent = file.name;
        if (fstatus) fstatus.textContent = `${(file.size / 1024 / 1024).toFixed(2)} MB · Ready to save · Hover to preview`;
        if (drop) drop.classList.add('has-file');

        if ($('#dName') && !$('#dName').value) {
            $('#dName').value = file.name.replace(/\.[^.]+$/, '');
        }
    }

    function gotoDocs(jobNo) {
        switchTab('docs');
        const dJob = $('#dJob');
        if (dJob && jobNo) {
            let opt = [...dJob.options].find(o => o.value === jobNo);
            if (!opt) {
                opt = document.createElement('option');
                opt.value = jobNo;
                opt.textContent = jobNo;
                dJob.appendChild(opt);
                if (typeof window.reinitCustomDropdownById === 'function') {
                    window.reinitCustomDropdownById('dJob');
                }
            }
            dJob.value = jobNo;
            dJobNo = jobNo;
            try { localStorage.setItem('sepdoc_active_job', jobNo); } catch (e) { }
            setFormDropdown('dJob', jobNo, jobNo);
            dEditDocCode = null;
            dFileObj = null;
            if ($('#drop')) $('#drop').classList.remove('has-file');
            if ($('#fname')) $('#fname').textContent = 'No file chosen';
            if ($('#dFileStatus')) $('#dFileStatus').textContent = '';
            loadJobDocs();
        }
    }

    async function loadJobDocs() {
        if (!dJobNo) {
            if ($('#dMode')) $('#dMode').value = '';
            if ($('#dBoe')) $('#dBoe').value = '';
            if ($('#dDate')) $('#dDate').value = '';
            if ($('#dCust')) $('#dCust').value = '';
            if ($('#dAddr')) $('#dAddr').value = '';
            jobDocuments = [];
            renderDocTable();
            return;
        }

        try {
            // Load main details
            const detRes = await fetch(`/SepDocUpdate/GetJobDetailsForUpload?jobNo=${encodeURIComponent(dJobNo)}`);
            if (detRes.ok) {
                const info = await detRes.json();
                if ($('#dMode')) $('#dMode').value = info.shipmentMode || info.ShipmentMode || '';
                if ($('#dBoe')) $('#dBoe').value = info.beNo || info.BeNo || '';
                if ($('#dDate')) $('#dDate').value = info.date || info.Date || info.jobDateFormatted || '';
                if ($('#dCust')) $('#dCust').value = info.customerName || info.CustomerName || '';
                if ($('#dAddr')) $('#dAddr').value = info.customerAddress || info.CustomerAddress || '';
            }

            // Load documents
            const docRes = await fetch(`/SepDocUpdate/GetJobDocuments?jobNo=${encodeURIComponent(dJobNo)}`);
            if (docRes.ok) {
                jobDocuments = await docRes.json() || [];
                renderDocTable();
            }
        } catch (err) {
            console.error('Failed to load job documents', err);
        }
    }

    function renderDocTable() {
        const tbody = $('#dBody');
        if (!tbody) return;

        const countEl = $('#dCount');
        if (countEl) countEl.textContent = jobDocuments.length ? String(jobDocuments.length) : '0';

        if (!jobDocuments.length) {
            tbody.innerHTML = `
                <tr>
                    <td colspan="5" style="text-align:center;padding:36px 14px;color:var(--muted)">
                        <div style="font-size:32px;margin-bottom:8px;opacity:.5;"><i class="fa-regular fa-folder-open"></i></div>
                        <div style="font-size:13.5px;font-weight:600;">${dJobNo ? 'No documents uploaded yet.' : 'Select a Job No above to view and manage its documents.'}</div>
                        <div style="font-size:11.5px;margin-top:4px;">Upload files using the form below.</div>
                    </td>
                </tr>
            `;
            return;
        }

        tbody.innerHTML = jobDocuments.map((d, i) => {
            const docCode = d.docCode || d.DocCode || '';
            const docName = d.documentName || d.DocumentName || '';
            const desc = d.documentDiscription || d.DocumentDiscription || d.description || d.Description || '—';
            const fileName = d.documentType || d.DocumentType || d.fileName || d.FileName || 'View file';
            const isSelected = dEditDocCode === docCode;

            return `
                <tr class="${isSelected ? 'sel' : ''}">
                    <td style="text-align:center"><input type="checkbox" class="dchk" data-code="${esc(docCode)}" style="cursor:pointer"></td>
                    <td style="text-align:center;font-weight:600;color:var(--muted)"><a class="jn" data-edit="${esc(docCode)}" title="Edit document details">${i + 1}</a></td>
                    <td>
                        <div style="display:flex;align-items:center;gap:8px;">
                            <i class="fa-regular fa-file-lines" style="color:var(--brand2);font-size:14px;"></i>
                            <span style="font-weight:600;color:var(--ink);">${esc(docName)}</span>
                        </div>
                    </td>
                    <td><span style="color:var(--muted);font-size:12.5px;">${esc(desc)}</span></td>
                    <td>
                        <div style="display:flex;align-items:center;gap:6px;">
                            <a class="jn" style="color:var(--brand2);display:inline-flex;align-items:center;gap:5px;max-width:240px;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;" data-open="${esc(docCode)}" title="Click to view file">
                                <i class="fa-solid fa-paperclip"></i>
                                <span style="overflow:hidden;text-overflow:ellipsis;">${esc(fileName)}</span>
                            </a>
                            <button type="button" class="iconb" style="width:24px;height:24px;font-size:11px;" data-open="${esc(docCode)}" title="Preview file">
                                <i class="fa-solid fa-eye"></i>
                            </button>
                        </div>
                    </td>
                </tr>
            `;
        }).join('');
    }

    function loadDocIntoForm(docCode) {
        const doc = jobDocuments.find(d => (d.docCode || d.DocCode) === docCode);
        if (!doc) return;
        dEditDocCode = docCode;
        dFileObj = null;

        const name = doc.documentName || doc.DocumentName || '';
        const desc = doc.documentDiscription || doc.DocumentDiscription || doc.description || doc.Description || '';
        const fileName = doc.documentType || doc.DocumentType || doc.fileName || doc.FileName || '';
        const lDate = doc.lDate || doc.LDate || doc.entryDateFormatted || '—';
        const mDate = doc.modifyDate || doc.ModifyDate || doc.modifyDateFormatted || '—';

        if ($('#dName')) $('#dName').value = name;
        if ($('#dDesc')) $('#dDesc').value = desc;
        if ($('#dEntry')) $('#dEntry').innerHTML = `<i class="fa-regular fa-clock" style="margin-right:4px"></i> Entry Date: ${esc(lDate)}`;
        if ($('#dMod')) $('#dMod').innerHTML = `<i class="fa-solid fa-pen-nib" style="margin-right:4px"></i> Last Modify Date: ${esc(mDate)}`;

        const drop = $('#drop');
        const fname = $('#fname');
        const fstatus = $('#dFileStatus');

        if (fileName) {
            if (fname) fname.textContent = fileName;
            if (fstatus) fstatus.textContent = 'Existing uploaded file · Hover to preview or click Change';
            if (drop) drop.classList.add('has-file');
        } else {
            if (fname) fname.textContent = 'No file chosen';
            if (fstatus) fstatus.textContent = '';
            if (drop) drop.classList.remove('has-file');
        }

        renderDocTable();
    }

    async function saveDocument() {
        if (!dJobNo) {
            toast('Please select a Job No first', 1);
            return;
        }

        const name = $('#dName')?.value.trim();
        if (!name) {
            toast('Document Name is required', 1);
            $('#dName')?.focus();
            return;
        }

        if (!dEditDocCode && !dFileObj) {
            toast('Please select a file to upload', 1);
            return;
        }

        const formData = new FormData();
        formData.append('JobNo', dJobNo);
        formData.append('DocumentName', name);
        formData.append('Description', $('#dDesc')?.value.trim() || '');
        if (dEditDocCode) formData.append('DocCode', dEditDocCode);
        if (dFileObj) formData.append('uploadFile', dFileObj);

        const token = getAntiForgeryToken();
        try {
            const res = await fetch('/SepDocUpdate/UploadDocument', {
                method: 'POST',
                headers: { 'RequestVerificationToken': token },
                body: formData
            });
            const data = await res.json();
            if (data.success) {
                toast(data.message || 'Document saved successfully');
                dEditDocCode = null;
                dFileObj = null;
                if ($('#dName')) $('#dName').value = '';
                if ($('#dDesc')) $('#dDesc').value = '';
                if ($('#fname')) $('#fname').textContent = 'No file chosen';
                if ($('#dFileStatus')) $('#dFileStatus').textContent = '';
                if ($('#drop')) $('#drop').classList.remove('has-file');
                loadJobDocs();
                loadGrid();
            } else {
                toast(data.message || 'Failed to save document', 1);
            }
        } catch (err) {
            console.error('Upload error', err);
            toast('Network error uploading document', 1);
        }
    }

    async function deleteDocuments() {
        if (!dJobNo) {
            toast('Please select a Job No', 1);
            return;
        }
        const checked = $$('.dchk:checked').map(c => c.dataset.code);
        if (!checked.length) {
            toast('Select documents to delete', 1);
            return;
        }

        if (!confirm(`Delete ${checked.length} document(s)?`)) return;

        const token = getAntiForgeryToken();
        try {
            const res = await fetch('/SepDocUpdate/DeleteDocuments', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                    'RequestVerificationToken': token
                },
                body: JSON.stringify({ JobNo: dJobNo, DocCodes: checked })
            });
            const data = await res.json();
            if (data.success) {
                toast(data.message || 'Deleted successfully');
                dEditDocCode = null;
                dFileObj = null;
                if ($('#drop')) $('#drop').classList.remove('has-file');
                if ($('#fname')) $('#fname').textContent = 'No file chosen';
                if ($('#dFileStatus')) $('#dFileStatus').textContent = '';
                loadJobDocs();
                loadGrid();
            } else {
                toast(data.message || 'Failed to delete documents', 1);
            }
        } catch (err) {
            console.error('Delete error', err);
            toast('Network error deleting documents', 1);
        }
    }

    function previewFile(url, fileName) {
        const modalEl = document.getElementById('docPreviewModal');
        const container = document.getElementById('docPreviewContainer');
        const dlBtn = document.getElementById('docPreviewDownloadBtn');
        const info = document.getElementById('docPreviewFileInfo');

        if (!modalEl || !container) return;

        const ext = (fileName || url || '').split('.').pop().toLowerCase();
        dlBtn.href = url;
        dlBtn.setAttribute('download', fileName || 'document');
        info.textContent = fileName || '';

        if (['pdf'].includes(ext)) {
            container.innerHTML = `<iframe src="${url}" style="width:100%;height:75vh;border:none;"></iframe>`;
        } else if (['jpg', 'jpeg', 'png', 'gif', 'webp', 'bmp'].includes(ext)) {
            container.innerHTML = `<img src="${url}" alt="Preview" style="max-width:100%;max-height:75vh;object-fit:contain;border-radius:8px;" />`;
        } else {
            container.innerHTML = `
                <div class="py-5 text-center">
                    <i class="fas fa-file-alt fa-4x text-muted mb-3"></i>
                    <p class="mb-2">Preview not supported for this file type.</p>
                    <a href="${url}" download="${fileName || 'document'}" class="btn primary sm">Download File</a>
                </div>
            `;
        }

        if (window.bootstrap && window.bootstrap.Modal) {
            const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
            modal.show();
        } else {
            window.open(url, '_blank');
        }
    }

    /* =====================================================================
       TAB SWITCHING & GLOBAL SHORTCUTS
       ===================================================================== */
    function getInitialTab() {
        const hash = (window.location.hash || '').replace('#', '').toLowerCase();
        if (hash === 'docs' || hash === 'document' || hash === 'tab-docs') return 'docs';
        if (hash === 'jobs' || hash === 'job' || hash === 'tab-jobs') return 'jobs';
        try {
            const saved = localStorage.getItem('sepdoc_active_tab') || sessionStorage.getItem('sepdoc_active_tab');
            if (saved === 'docs' || saved === 'jobs') return saved;
        } catch (e) { }
        return 'jobs';
    }

    function switchTab(t) {
        if (!t || (t !== 'docs' && t !== 'jobs')) t = 'jobs';
        $$('.tab').forEach(b => b.classList.toggle('active', b.dataset.tab === t));
        $('#tab-jobs').classList.toggle('hidden', t !== 'jobs');
        $('#tab-docs').classList.toggle('hidden', t !== 'docs');
        $('#pageTitle').textContent = (t === 'jobs') ? 'Documentation/Job Entry' : 'Document Upload Info';
        $('#newJobBtn').classList.toggle('hidden', t !== 'jobs');

        try {
            localStorage.setItem('sepdoc_active_tab', t);
            sessionStorage.setItem('sepdoc_active_tab', t);
        } catch (e) { }

        if (window.history && window.history.replaceState) {
            window.history.replaceState(null, null, '#' + t);
        }

        if (t === 'docs' && typeof window.initCustomDropdowns === 'function') {
            window.initCustomDropdowns('#tab-docs', false);
        }
    }

    function setupTabListeners() {
        $$('.tab').forEach(b => {
            b.addEventListener('click', () => switchTab(b.dataset.tab));
        });

        window.addEventListener('hashchange', () => {
            const currentTab = getInitialTab();
            switchTab(currentTab);
        });

        // Restore active tab on load
        const initTab = getInitialTab();
        switchTab(initTab);

        if (initTab === 'docs') {
            try {
                const savedJob = localStorage.getItem('sepdoc_active_job');
                if (savedJob) {
                    setTimeout(() => gotoDocs(savedJob), 150);
                }
            } catch (e) { }
        }

        const newJobBtn = $('#newJobBtn');
        if (newJobBtn) newJobBtn.addEventListener('click', () => openJob(''));

        const favBtn = $('#favBtn');
        if (favBtn) favBtn.addEventListener('click', () => toast('Added to favorites ★'));

        document.addEventListener('keydown', e => {
            const modalOpen = !$('#jobOverlay')?.classList.contains('hidden');
            if (e.key === 'Escape' && modalOpen) {
                closeJob();
            }
            if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's' && modalOpen) {
                e.preventDefault();
                saveJob(false);
            }
            if (e.altKey && e.key.toLowerCase() === 'n') {
                e.preventDefault();
                openJob('');
            }
        });
    }

    // Initialization
    function init() {
        if (window.custom_Datepicker && typeof window.custom_Datepicker.initAll === 'function') {
            window.custom_Datepicker.initAll('.filters input.custom-datepicker');
        }
        if (typeof window.initCustomDropdowns === 'function') {
            window.initCustomDropdowns('.filters', false);
            window.initCustomDropdowns('#tab-docs', false);
        }

        setupFilterListeners();
        setupPanelDelegation();
        wireModalEvents();
        wireDocTabEvents();
        setupTabListeners();

        // Render initial UI immediately so dashboard cards & panels never stay blank
        renderKPIs({
            totalJobs: 0,
            pendingJobs: 0,
            inTransitJobs: 0,
            deliveredJobs: 0,
            avgClearanceDays: 5.0,
            onTimeDeliveryRate: 100,
            docsPendingJobs: 0,
            arrivalsNext7Days: 0,
            totalInvoiceValueBDT: 0
        });
        renderModesPanel([]);
        renderStatusPanel([], 0);
        renderArrivals();

        applyQuickRange('last90');
        refreshAll();
        ensureResponsiveGrid();
        window.addEventListener('resize', ensureResponsiveGrid);
    }

    function ensureResponsiveGrid() {
        const grid = $('#grid');
        const wrap = $('.grid-wrap');
        if (grid) {
            grid.style.tableLayout = 'fixed';
            grid.style.width = '100%';
            grid.style.minWidth = '0px';
            grid.style.maxWidth = '100%';
        }
        if (wrap) {
            if (window.innerWidth >= 1050) {
                wrap.style.overflowX = 'hidden';
            } else {
                wrap.style.overflowX = 'auto';
            }
        }
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }

})();
