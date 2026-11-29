/**
 * Swift Logistics ERP - Clearing & Forwarding Suite
 * Bill Adjustment Entry (Debit Note & Credit Note)
 * Single-Screen SPA Engine
 */

// Selector helpers
const qs = s => document.querySelector(s);
const qsa = s => document.querySelectorAll(s);

// =========================================================================
// MASTER DATA & HELPERS
// =========================================================================
let HEADS = [];

function mapRawHeads(rawList) {
    if (!Array.isArray(rawList)) return [];
    return rawList.map((h, i) => {
        const hName = h.chcHead || h.name || h.description || h.chcId || ('Head ' + (i + 1));
        let gName = h.group || 'Receiptable';
        if (/agency|commission/i.test(hName)) gName = 'Agency Commission';
        else if (/transport/i.test(hName)) gName = 'Transport';
        else if (h.isReceiptable === false || /processing|miscellaneous/i.test(hName)) gName = 'Non-Receiptable';
        return {
            id: i + 1,
            chcId: h.chcId || String(h.id || (i + 1)),
            name: hName,
            group: gName,
            rec: h.isReceiptable !== false
        };
    });
}

if (typeof window !== 'undefined' && window.INITIAL_CHC_HEADS && window.INITIAL_CHC_HEADS.length) {
    HEADS = mapRawHeads(window.INITIAL_CHC_HEADS);
}

function fetchChargeHeads(callback) {
    if (HEADS && HEADS.length) {
        if (typeof callback === 'function') callback(HEADS);
        return;
    }
    jQuery.ajax({
        url: '/BillAdjustment/GetChcHeads',
        type: 'GET',
        success: function (res) {
            if (res && res.success && res.data && res.data.length) {
                HEADS = mapRawHeads(res.data);
                if (state.bill) {
                    renderLines();
                } else {
                    initAddHeadDropdown();
                    initWHeadDropdown();
                }
                if (typeof callback === 'function') callback(HEADS);
            }
        }
    });
}

const FIELDS = [
    { id: 101, name: 'ITC – Input Tax Credit' },
    { id: 102, name: 'CV – Customs Value' },
    { id: 103, name: 'VAT Curr. Acc on C&F' },
    { id: 104, name: 'VAT Curr. Acc on Transport' }
];

const EXPS = [
    { id: 201, name: 'Other Receipted Charges (Custom)', rec: true },
    { id: 202, name: 'Association Fee (Custom)', rec: true },
    { id: 203, name: 'Court Fee & Stamp (Custom)', rec: true },
    { id: 204, name: 'Other Duty & Tax (Custom)', rec: true },
    { id: 205, name: 'Labor/Loader/Tracking Charges (Custom)', rec: true },
    { id: 206, name: 'EPZ Gate Handling Charge. (Custom)', rec: false },
    { id: 207, name: 'Customs Handling Purpose (Custom)', rec: false },
    { id: 208, name: 'Miscellaneous Expenses (With prior approval) (Custom)', rec: false }
];

const headById = id => HEADS.find(h => String(h.id) === String(id) || String(h.chcId) === String(id)) || FIELDS.find(f => String(f.id) === String(id));

// State Object
const state = {
    page: 1,
    bill: null,
    rows: [],
    frows: [],
    erows: [],
    history: [],
    addedHids: new Set(),
    view: 'dash',
    isSaving: false,
    allBills: [],
    kpis: {}
};

const esc = s => String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const r2 = n => Math.round((Number(n || 0) + Number.EPSILON) * 100) / 100;
const fmt = n => r2(n).toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const sgn = n => (n > 0 ? '+' : n < 0 ? '−' : '') + fmt(Math.abs(n));
const dmy = iso => {
    if (!iso) return '—';
    if (iso.includes('T')) iso = iso.split('T')[0];
    const parts = iso.split('-');
    if (parts.length === 3) return parts[2] + '/' + parts[1] + '/' + parts[0];
    return iso;
};
const pad = (n, l) => String(n).padStart(l, '0');
const nowISO = () => {
    const d = new Date();
    return d.getFullYear() + '-' + pad(d.getMonth() + 1, 2) + '-' + pad(d.getDate(), 2);
};
const YEAR = () => String(new Date().getFullYear());

function toast(msg, isError) {
    if (typeof toastr !== 'undefined') {
        if (isError) toastr.error(msg);
        else toastr.success(msg);
    } else {
        alert(msg);
    }
}

const typeBadge = t => {
    if (t === 'DN' || t === 'Debit Note') return '<span class="badge badge-dn">Debit Note</span>';
    if (t === 'CN' || t === 'Credit Note') return '<span class="badge badge-cn">Credit Note</span>';
    if (t === 'DN+CN') return '<span class="badge badge-both">DN + CN</span>';
    return '<span class="badge badge-none">No adjustment</span>';
};

// =========================================================================
// CALCULATION & JOURNAL ENGINE
// =========================================================================
function narrate(kind, b, lines, reason) {
    const pick = lines.filter(l => kind === 'DN' ? l.diff > 0 : l.diff < 0);
    const parts = pick.map(l => l.exp
        ? l.name + ' included in bill (Tk. ' + fmt(l.diff) + ')'
        : l.name + ' by Tk. ' + fmt(Math.abs(l.diff)) + ' (Tk. ' + fmt(l.before) + ' to Tk. ' + fmt(l.after) + ')');
    return 'Being ' + (kind === 'DN' ? 'Debit' : 'Credit') + ' Note raised against Bill ' + b.no + ' dated ' + dmy(b.date) + ', Job ' + b.job + ', Customer ' + b.customer + ', for ' + (kind === 'DN' ? 'increase' : 'decrease') + ' in ' + parts.join('; ') + '. Reason: ' + ((reason || '').trim() || '—') + '.';
}

function buildJournals(b, lines, reason) {
    if (!b) return [];
    const ar = 'Accounts Receivable – ' + (b.customer || 'Customer');
    const inc = lines.filter(l => l.diff > 0);
    const dec = lines.filter(l => l.diff < 0);
    const out = [];

    if (inc.length) {
        const tot = r2(inc.reduce((s, l) => s + l.diff, 0));
        out.push({
            kind: 'DN',
            noteNo: 'DN-' + YEAR() + '-PROV',
            jvNo: 'JV-' + YEAR() + '-PROV',
            amount: tot,
            narr: narrate('DN', b, lines, reason),
            rows: [{ acct: ar, dr: tot, cr: 0 }, ...inc.map(l => ({ acct: l.name, dr: 0, cr: r2(l.diff) }))]
        });
    }

    if (dec.length) {
        const tot = r2(dec.reduce((s, l) => s - l.diff, 0));
        out.push({
            kind: 'CN',
            noteNo: 'CN-' + YEAR() + '-PROV',
            jvNo: 'JV-' + YEAR() + '-PROV',
            amount: tot,
            narr: narrate('CN', b, lines, reason),
            rows: [...dec.map(l => ({ acct: l.name, dr: r2(-l.diff), cr: 0 })), { acct: ar, dr: 0, cr: tot }]
        });
    }

    return out;
}

function jvHTML(x, date, prov) {
    const dr = r2(x.rows.reduce((a, r) => a + (r.dr || 0), 0));
    const cr = r2(x.rows.reduce((a, r) => a + (r.cr || 0), 0));
    const dn = x.kind === 'DN';
    return '<div class="jv">' +
        '<div class="jv-h"><span>' + (dn ? 'Debit Note · ' : 'Credit Note · ') + esc(x.noteNo) + '</span><span class="badge ' + (dn ? 'badge-dn' : 'badge-cn') + '">' + fmt(x.amount) + '</span></div>' +
        '<table><thead><tr><th>Account Head</th><th class="num">Debit (Tk.)</th><th class="num">Credit (Tk.)</th></tr></thead><tbody>' +
        x.rows.map(r => '<tr><td>' + esc(r.acct) + '</td><td class="num">' + (r.dr ? fmt(r.dr) : '') + '</td><td class="num">' + (r.cr ? fmt(r.cr) : '') + '</td></tr>').join('') +
        '</tbody><tfoot><tr><td>Total</td><td class="num">' + fmt(dr) + '</td><td class="num">' + fmt(cr) + '</td></tr></tfoot></table>' +
        '<div class="narr">' + esc(x.narr) + '</div>' +
        '<div class="jv-m"><span>Voucher: <i>' + esc(x.jvNo) + '</i>' + (prov ? ' (provisional)' : '') + '</span> &nbsp;·&nbsp; <span>Date: ' + dmy(date) + '</span></div></div>';
}

function billStats(b) {
    if (!b) return { orig: 0, dn: 0, cn: 0, net: 0, cur: 0, list: [] };
    const list = state.history || [];
    const orig = Number(b.origAmount || 0);
    const dn = list.reduce((s, a) => s + (a.dn || 0), 0);
    const cn = list.reduce((s, a) => s + (a.cn || 0), 0);
    return { list, orig, dn, cn, net: dn - cn, cur: orig + dn - cn };
}

const curTotal = () => billStats(state.bill).cur;

function wholeFromNew() {
    const c = curTotal();
    const wNewEl = qs('#wNew');
    const wDiffEl = qs('#wDiff');
    const wNew = wNewEl ? (+wNewEl.value || 0) : 0;
    if (wDiffEl) wDiffEl.value = r2(wNew - c);
    recalc();
}

function wholeFromDiff() {
    const c = curTotal();
    const wDiffEl = qs('#wDiff');
    const wNewEl = qs('#wNew');
    const wDiff = wDiffEl ? (+wDiffEl.value || 0) : 0;
    if (wNewEl) wNewEl.value = r2(c + wDiff);
    recalc();
}

function rowChange(hid, el) {
    const target = state.rows.find(x => x.hid === hid);
    if (target) target.nw = +el.value || 0;
    recalc();
}

function addHead() {
    const addHeadEl = qs('#addHead');
    const addAmtEl = qs('#addAmt');
    const selVal = (addHeadEl ? addHeadEl.value : '').trim();
    const amt = addAmtEl ? (+addAmtEl.value || 0) : 0;
    if (!selVal) {
        toast('Please select a head to add', true);
        return;
    }
    if (!(amt > 0)) {
        toast('Enter an amount for the new head', true);
        return;
    }
    const h = HEADS.find(x => String(x.chcId) === String(selVal) || String(x.id) === String(selVal)) || headById(selVal);
    if (h) {
        const existing = state.rows.find(r => String(r.chcId) === String(h.chcId));
        if (existing) {
            existing.nw = amt;
            toast('Updated amount for ' + h.name);
        } else {
            state.addedHids.add(h.id);
            state.rows.push({
                hid: h.id || (state.rows.length + 1),
                chcId: h.chcId || String(h.id),
                name: h.name,
                group: h.group || 'Receiptable',
                rec: h.rec !== false,
                cur: 0,
                nw: amt
            });
        }
        if (addAmtEl) addAmtEl.value = '';
    }
    renderLines();
}

function initAddHeadDropdown() {
    const $el = $('#addHead');
    if ($el.length) {
        var existing = $el.data('customDdInstance');
        if (existing && typeof existing.destroy === 'function') {
            existing.destroy();
        } else {
            $el.nextAll('.custom-dd-wrapper').first().remove();
            $el.show();
        }
        $el.removeData('customDdInstance');

        const items = HEADS && HEADS.length
            ? HEADS.map(h => ({ id: String(h.chcId || h.id), text: h.name }))
            : [];

        if (typeof customDropdownSingle === 'function') {
            var inst = new customDropdownSingle('#addHead', {
                placeholder: 'Select Head to Add',
                showClear: true,
                showCopyId: false,
                items: items
            }).init();
            $el.data('customDdInstance', inst);
        } else if (typeof initCustomDropdowns === 'function') {
            initCustomDropdowns($('#chcBody, #linesBody'), true);
        }
    }
}

function initWHeadDropdown() {
    const $el = $('#wHead');
    if ($el.length) {
        var existing = $el.data('customDdInstance');
        if (existing && typeof existing.destroy === 'function') {
            existing.destroy();
        } else {
            $el.nextAll('.custom-dd-wrapper').first().remove();
            $el.show();
        }
        $el.removeData('customDdInstance');

        const items = HEADS && HEADS.length
            ? HEADS.map(h => ({ id: String(h.chcId || h.id), text: h.name }))
            : [];

        if (typeof customDropdownSingle === 'function') {
            var inst = new customDropdownSingle('#wHead', {
                placeholder: 'Select Head',
                showClear: false,
                showCopyId: false,
                items: items,
                onChange: function () {
                    recalc();
                }
            }).init();
            $el.data('customDdInstance', inst);
        } else if (typeof initCustomDropdowns === 'function') {
            initCustomDropdowns($('#linesBody'), true);
        }
        $el.off('change.wHead').on('change.wHead', recalc);
    }
}

function toggleBillInfo() {
    const body = $('#billInfoBody');
    if (body.is(':visible')) {
        collapseBillInfo();
    } else {
        expandBillInfo();
    }
}

function expandBillInfo() {
    $('#billInfoBody').slideDown(200);
    $('#btnToggleBillInfo').attr('aria-expanded', 'true');
    $('#billInfoToggleText').text('Hide');
    $('#billInfoChevron').addClass('rotated');
}

function collapseBillInfo() {
    $('#billInfoBody').slideUp(200);
    $('#btnToggleBillInfo').attr('aria-expanded', 'false');
    $('#billInfoToggleText').text('Show');
    $('#billInfoChevron').removeClass('rotated');
}

function fieldLines() {
    return state.frows.filter(r => r2(r.nw - r.cur) !== 0).map(r => ({
        hid: r.hid,
        chcId: String(r.hid),
        name: r.name,
        group: 'ITC/CV/VAT',
        rec: false,
        before: r.cur,
        after: r2(r.nw),
        diff: r2(r.nw - r.cur)
    }));
}

function expLines() {
    return state.erows.map(r => {
        const before = r.wasIncluded ? r.amount : 0;
        const after = r.incl ? r.amount : 0;
        const diff = r2(after - before);
        return {
            hid: r.eid,
            chcId: String(r.expenseId || r.eid),
            name: 'Expense – ' + r.name,
            group: r.rec ? 'Receiptable' : 'Non-Receiptable',
            rec: r.rec,
            before: before,
            after: after,
            diff: diff,
            exp: true
        };
    }).filter(r => r.diff !== 0);
}

function currentLines() {
    const b = state.bill;
    if (!b) return [];
    let out = [];

    if (mode() === 'whole') {
        const wDiffEl = qs('#wDiff');
        const diff = wDiffEl ? r2(+wDiffEl.value || 0) : 0;
        if (diff !== 0) {
            const wHeadEl = qs('#wHead');
            const selId = wHeadEl ? wHeadEl.value : '1';
            const h = headById(selId) || { name: 'Agency Commission', chcId: '0' };
            out.push({
                hid: 0,
                chcId: h.chcId || selId || '0',
                name: 'Bill Adjustment – ' + h.name,
                before: curTotal(),
                after: r2(curTotal() + diff),
                diff: diff
            });
        }
        return out.concat(fieldLines(), expLines());
    }

    // CHC Head Changes
    out = out.concat(state.rows.filter(r => r2(r.nw - r.cur) !== 0).map(r => ({
        hid: r.hid,
        chcId: r.chcId || String(r.hid),
        name: r.name,
        group: r.group,
        rec: r.rec,
        before: r.cur,
        after: r2(r.nw),
        diff: r2(r.nw - r.cur)
    })));

    return out.concat(fieldLines(), expLines());
}

function recalc() {
    const b = state.bill;
    if (!b) return;

    const lines = currentLines();
    const reasonEl = qs('#reason');
    const reason = (reasonEl ? reasonEl.value : '').trim();
    const j = buildJournals(b, lines, reason);
    const s = billStats(b);
    const adjDateEl = qs('#adjDate');
    const date = (adjDateEl ? adjDateEl.value : '') || nowISO();

    const dn = r2(lines.filter(l => l.diff > 0).reduce((x, l) => x + l.diff, 0));
    const cn = r2(lines.filter(l => l.diff < 0).reduce((x, l) => x - l.diff, 0));
    const net = r2(dn - cn);

    const fnet = r2(lines.filter(l => l.hid > 100 && l.hid < 200).reduce((x, l) => x + l.diff, 0));
    const enet = r2(lines.filter(l => l.exp).reduce((x, l) => x + l.diff, 0));

    // Update inline differences & badges for CHC and Fields
    [...state.rows, ...state.frows].forEach(r => {
        const d = r2(r.nw - r.cur);
        const c = qs('#d' + r.hid);
        const n = qs('#n' + r.hid);
        if (c) {
            c.innerHTML = d !== 0
                ? '<span class="' + (d > 0 ? 'text-danger fw-bold' : 'text-success fw-bold') + '">' + sgn(d) + '</span>'
                : '<span class="text-muted">0.00</span>';
        }
        if (n) {
            n.innerHTML = d > 0 ? '<span class="badge badge-dn">DN</span>' : d < 0 ? '<span class="badge badge-cn">CN</span>' : '';
        }
    });

    // Update Section 3.3 note badges
    state.erows.forEach(r => {
        const before = r.wasIncluded ? r.amount : 0;
        const after = r.incl ? r.amount : 0;
        const diff = r2(after - before);
        const nEl = qs('#expNote' + r.eid);
        if (nEl) {
            if (diff > 0) {
                nEl.innerHTML = '<span class="badge badge-dn">+ ' + fmt(diff) + ' (DN)</span>';
            } else if (diff < 0) {
                nEl.innerHTML = '<span class="badge badge-cn">− ' + fmt(Math.abs(diff)) + ' (CN)</span>';
            } else if (r.wasIncluded) {
                nEl.innerHTML = '<span class="badge badge-none text-muted">Billed</span>';
            } else {
                nEl.innerHTML = '<span class="text-muted">—</span>';
            }
        }
    });

    const tI = qs('#tI');
    if (tI) {
        tI.innerHTML = (enet !== 0
            ? '<span class="' + (enet > 0 ? 'text-danger fw-bold' : 'text-success fw-bold') + '">' + sgn(enet) + '</span>'
            : '<span class="text-muted">0.00</span>');
    }

    if (mode() === 'whole') {
        const wHint = qs('#wHint');
        if (wHint) {
            const wd = r2((+(qs('#wNew') ? qs('#wNew').value : 0) || 0) - curTotal());
            if (wd > 0) {
                wHint.className = 'bighint dn';
                wHint.innerHTML = '<span>▲ Amount increased → <u>Debit Note</u></span><b class="amt">Tk. ' + fmt(wd) + '</b>';
            } else if (wd < 0) {
                wHint.className = 'bighint cn';
                wHint.innerHTML = '<span>▼ Amount decreased → <u>Credit Note</u></span><b class="amt">Tk. ' + fmt(-wd) + '</b>';
            } else {
                wHint.className = 'bighint';
                wHint.innerHTML = '<span>No lump-sum change – enter the new net bill amount or the ± difference.</span>';
            }
        }
    }

    // Update Summary Card (matching mockup sumlist layout)
    const sumEl = qs('#summary');
    if (sumEl) {
        sumEl.innerHTML =
            '<div><span>Original bill amount</span><b>Tk. ' + fmt(s.orig) + '</b></div>' +
            '<div><span>Earlier adjustments (' + s.list.length + ')</span><b>' + sgn(s.net) + '</b></div>' +
            '<div><span>Current amount</span><b>Tk. ' + fmt(s.cur) + '</b></div>' +
            '<div class="dn"><span>Debit Note (increase)</span><b>' + (dn ? '+ ' + fmt(dn) : '0.00') + '</b></div>' +
            '<div class="cn"><span>Credit Note (decrease)</span><b>' + (cn ? '− ' + fmt(cn) : '0.00') + '</b></div>' +
            '<div class="text-muted" style="font-size:12px"><span>of which ITC / CV / VAT</span><b>' + sgn(fnet) + '</b></div>' +
            '<div class="text-muted" style="font-size:12px"><span>of which expenses included</span><b>' + sgn(enet) + '</b></div>' +
            '<div class="tot"><span>New bill amount</span><b>Tk. ' + fmt(s.cur + net) + '</b></div>' +
            '<div class="text-muted" style="font-size:12px"><span>Journals preview</span><b>' + j.length + '</b></div>';
    }

    // Update Journal Preview Card
    const jnlEl = qs('#journals');
    if (jnlEl) {
        if (!j.length) {
            jnlEl.innerHTML = '<span class="text-muted small">Nothing to post yet.</span>';
        } else {
            jnlEl.innerHTML = j.map(x => jvHTML(x, date, true)).join('');
        }
    }
}

// =========================================================================
// RENDER & HTML GENERATION
// =========================================================================
const mode = () => {
    const checked = qs('input[name=amode]:checked');
    return checked ? checked.value : 'head';
};

function headTableHTML() {
    const groups = ['Agency Commission', 'Receiptable', 'Non-Receiptable', 'Transport'];
    let body = '';

    groups.forEach(g => {
        const rs = state.rows.filter(r => r.group === g);
        if (!rs.length) return;
        body += '<tr><td colspan="6" style="background:#f6f9fa;font-weight:700;color:#003366">' + g + '</td></tr>';
        rs.forEach(r => {
            const hName = r.name || (HEADS.find(h => String(h.chcId) === String(r.chcId)) || {}).name || ('Head ' + r.hid);
            body += '<tr data-h="' + r.hid + '">' +
                '<td>' + esc(hName) + (state.addedHids.has(r.hid) ? ' <span class="badge badge-both ms-1">New</span>' : '') + '</td>' +
                '<td class="c">' + (r.rec ? '<span class="text-success fw-bold">Yes</span>' : '<span class="text-muted">No</span>') + '</td>' +
                '<td class="num">' + fmt(r.cur) + '</td>' +
                '<td class="num"><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end" value="' + r.nw + '" oninput="rowChange(' + r.hid + ',this)"></td>' +
                '<td class="num" id="d' + r.hid + '"></td>' +
                '<td class="c" id="n' + r.hid + '"></td></tr>';
        });
    });

    const otherRs = state.rows.filter(r => !groups.includes(r.group));
    if (otherRs.length) {
        body += '<tr><td colspan="6" style="background:#f6f9fa;font-weight:700;color:#003366">Other Charges</td></tr>';
        otherRs.forEach(r => {
            const hName = r.name || (HEADS.find(h => String(h.chcId) === String(r.chcId)) || {}).name || ('Head ' + r.hid);
            body += '<tr data-h="' + r.hid + '">' +
                '<td>' + esc(hName) + (state.addedHids.has(r.hid) ? ' <span class="badge badge-both ms-1">New</span>' : '') + '</td>' +
                '<td class="c">' + (r.rec ? '<span class="text-success fw-bold">Yes</span>' : '<span class="text-muted">No</span>') + '</td>' +
                '<td class="num">' + fmt(r.cur) + '</td>' +
                '<td class="num"><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end" value="' + r.nw + '" oninput="rowChange(' + r.hid + ',this)"></td>' +
                '<td class="num" id="d' + r.hid + '"></td>' +
                '<td class="c" id="n' + r.hid + '"></td></tr>';
        });
    }

    const topAddRow =
        '<div class="addrow"><label class="f"><span class="f-title">Add another head</span><select class="form-select form-select-sm custom-select-single" id="addHead" data-placeholder="Select Head to Add">' +
            '<option value="">Select Head to Add</option>' +
            HEADS.map(h => '<option value="' + esc(h.chcId || h.id) + '">' + esc(h.name) + '</option>').join('') +
        '</select></label>' +
        '<label class="f"><span class="f-title">Amount</span><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end" id="addAmt" placeholder="0.00"></label>' +
        '<button class="btn btn-sm btn-outline-primary" type="button" onclick="addHead()">＋ Add</button></div>';

    return topAddRow +
        '<table class="tbl lines resp"><colgroup><col style="width:38%"><col style="width:11%"><col style="width:15%"><col style="width:16%"><col style="width:12%"><col style="width:8%"></colgroup>' +
        '<thead><tr><th>CHC Head</th><th class="c">Receiptable</th><th class="num">Current</th><th class="num">New Amount</th><th class="num">Difference</th><th class="c">Note</th></tr></thead><tbody>' +
        (body || '<tr><td colspan="6" class="text-center text-muted py-3">No charge heads available.</td></tr>') +
        '</tbody></table>';
}

function renderFields() {
    const fb = qs('#fieldsBody');
    if (!fb) return;
    fb.innerHTML =
        '<table class="tbl lines resp"><colgroup><col style="width:34%"><col style="width:16%"><col style="width:18%"><col style="width:18%"><col style="width:14%"></colgroup>' +
        '<thead><tr><th>Field</th><th class="num">Current</th><th class="num">New Amount</th><th class="num">Difference</th><th class="c">Note</th></tr></thead><tbody>' +
        state.frows.map(r => '<tr><td><b>' + esc(r.name) + '</b></td><td class="num">' + fmt(r.cur) + '</td>' +
            '<td class="num"><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end" value="' + r.nw + '" oninput="fieldChange(' + r.hid + ',this)"></td>' +
            '<td class="num" id="d' + r.hid + '"></td><td class="c" id="n' + r.hid + '"></td></tr>').join('') +
        '</tbody></table>' +
        '<p class="note mt-2">An increase raises a Debit Note and a decrease a Credit Note; both can be raised together with the other adjustments.</p>';
}

function renderExp() {
    const eb = qs('#expBody');
    if (!eb) return;
    const rows = [...state.erows].sort((a, b2) => (b2.rec - a.rec) || a.eid - b2.eid);
    eb.innerHTML =
        '<table class="tbl resp"><colgroup><col style="width:6%"><col style="width:13%"><col style="width:39%"><col style="width:16%"><col style="width:14%"><col style="width:12%"></colgroup>' +
        '<thead><tr><th class="c">SL</th><th class="c">Receiptable</th><th>Expense Head</th><th class="num">Bill Amount</th><th class="c">Adjustment Note</th><th class="c">Include in Bill</th></tr></thead><tbody>' +
        rows.map((r, i) => {
            const before = r.wasIncluded ? r.amount : 0;
            const after = r.incl ? r.amount : 0;
            const diff = r2(after - before);
            let noteBadge = '<span class="text-muted">—</span>';
            if (diff > 0) {
                noteBadge = '<span class="badge badge-dn">+ ' + fmt(diff) + ' (DN)</span>';
            } else if (diff < 0) {
                noteBadge = '<span class="badge badge-cn">− ' + fmt(Math.abs(diff)) + ' (CN)</span>';
            } else if (r.wasIncluded) {
                noteBadge = '<span class="badge badge-none text-muted">Billed</span>';
            }

            return '<tr><td class="c">' + (i + 1) + '</td><td class="c">' + (r.rec ? '<span class="text-success fw-bold">Yes</span>' : '<span class="text-muted">No</span>') + '</td><td>' + esc(r.name) + '</td>' +
                '<td class="num">' + fmt(r.amount) + '</td>' +
                '<td class="c" id="expNote' + r.eid + '">' + noteBadge + '</td>' +
                '<td class="c"><input type="checkbox" class="form-check-input" ' + (r.incl ? 'checked' : '') + ' onchange="expIncl(' + r.eid + ',this)"></td></tr>';
        }).join('') +
        '</tbody><tfoot><tr><td colspan="3"><b>Receiptable total</b></td><td class="num"><b>' + fmt(rows.filter(r => r.rec).reduce((a, r) => a + r.amount, 0)) + '</b></td><td colspan="2"></td></tr>' +
        '<tr><td colspan="3"><b>Non-receiptable total</b></td><td class="num"><b>' + fmt(rows.filter(r => !r.rec).reduce((a, r) => a + r.amount, 0)) + '</b></td><td colspan="2"></td></tr>' +
        '<tr><td colspan="3"><b>Net Expense Adjustment (DN / CN)</b></td><td class="num" id="tI"></td><td colspan="2"></td></tr></tfoot></table>' +
        '<p class="note mt-2">Check an expense to include it in the bill (Debit Note). Uncheck an already-included expense to exclude it from the bill (Credit Note).</p>';
}

function fieldChange(hid, el) {
    const target = state.frows.find(x => x.hid === hid);
    if (target) target.nw = +el.value || 0;
    recalc();
}

function expIncl(eid, el) {
    const target = state.erows.find(x => x.eid === eid);
    if (target) target.incl = el.checked;
    recalc();
}

function renderLines() {
    const b = state.bill;
    if (!b) return;

    const s = billStats(b);
    const head = mode() === 'head';
    const linesCard = qs('#linesCard');
    const linesTitle = qs('#linesTitle');
    const linesTag = qs('#linesTag');
    const linesBody = qs('#linesBody');
    const fieldsCard = qs('#fieldsCard');
    const fieldsNo = qs('#fieldsNo');
    const chcCard = qs('#chcCard');
    const chcNo = qs('#chcNo');
    const chcBody = qs('#chcBody');
    const expCard = qs('#expCard');
    const expNo = qs('#expNo');
    const reasonCard = qs('#reasonCard');

    if (!head) {
        if (linesTitle) linesTitle.textContent = '3 · Entire Bill Adjustment';
        if (linesTag) linesTag.innerHTML = '<span class="badge badge-none">Single journal</span>';
        if (linesBody) {
            linesBody.innerHTML =
                '<div class="grid g4 mb-3">' +
                '<label class="f"><span class="f-title">Current Net Bill Amount</span><input type="text" class="form-control form-control-sm bg-light" id="wCur" readonly value="' + fmt(s.cur) + '"></label>' +
                '<label class="f"><span class="f-title">New Net Bill Amount</span><input type="number" step="0.01" min="0" class="form-control form-control-sm text-end fw-bold bg-light" id="wNew" readonly value="' + r2(s.cur) + '"></label>' +
                '<label class="f"><span class="f-title">Increase / Decrease (±)</span><input type="number" step="0.01" class="form-control form-control-sm text-end fw-bold" id="wDiff" value="0" oninput="wholeFromDiff()"></label>' +
                '<label class="f"><span class="f-title">Post under head</span><select class="form-select form-select-sm custom-select-single" id="wHead" data-placeholder="Select Head">' + HEADS.map((h, i) => '<option value="' + esc(h.chcId || h.id) + '"' + (i === 0 ? ' selected' : '') + '>' + esc(h.name) + '</option>').join('') + '</select></label>' +
                '</div>' +
                '<div id="wHint" class="bighint"><span>No change in total bill amount</span><b class="amt">0.00</b></div>';

            initWHeadDropdown();
        }
        if (chcBody) chcBody.innerHTML = headTableHTML();

        if (linesCard) linesCard.style.order = 3;
        if (fieldsCard) fieldsCard.style.order = 4;
        if (chcCard) { chcCard.style.order = 5; chcCard.style.display = ''; }
        if (expCard) expCard.style.order = 6;
        if (reasonCard) reasonCard.style.order = 7;

        if (fieldsNo) fieldsNo.textContent = '3.1';
        if (chcNo) chcNo.textContent = '3.2';
        if (expNo) expNo.textContent = '3.3';
    } else {
        if (linesTitle) linesTitle.textContent = '3.2 · Custom Handling Charge';
        if (linesTag) linesTag.innerHTML = '<span class="badge badge-both">Up to two journals</span>';
        if (chcBody) chcBody.innerHTML = '';
        if (chcCard) { chcCard.style.display = 'none'; }
        if (linesBody) {
            linesBody.innerHTML = headTableHTML();
        }

        if (fieldsCard) fieldsCard.style.order = 3;
        if (linesCard) linesCard.style.order = 4;
        if (expCard) expCard.style.order = 5;
        if (chcCard) chcCard.style.order = 6;
        if (reasonCard) reasonCard.style.order = 7;

        if (fieldsNo) fieldsNo.textContent = '3.1';
        if (expNo) expNo.textContent = '3.3';
    }

    initAddHeadDropdown();
    renderFields();
    renderExp();
    recalc();
}

// Global render functions for _CustomGrid on Previous Adjustments
window.renderHistAdjNo = function (data, type, row) {
    return '<b>' + esc(data || (row && (row.adjustmentNo || row.no))) + '</b>';
};
window.renderHistDate = function (data, type, row) {
    return dmy(data);
};
window.renderHistMode = function (data, type, row) {
    return data === 'whole' ? 'Entire bill' : 'Head-wise';
};
window.renderHistType = function (data, type, row) {
    return typeBadge(data);
};
window.renderHistDn = function (data, type, row) {
    return Number(data || 0) ? fmt(data) : '—';
};
window.renderHistCn = function (data, type, row) {
    return Number(data || 0) ? fmt(data) : '—';
};
window.renderHistReason = function (data, type, row) {
    var reason = esc(data || '');
    var vNos = (row && (row.vouchers || row.voucherNos)) ? '<small class="d-block text-muted mt-1">' + esc(row.vouchers || row.voucherNos) + '</small>' : '';
    return '<span style="font-size:12px">' + reason + '</span>' + vNos;
};
window.renderHistNet = function (data, type, row) {
    const net = Number(data || 0);
    const cls = net > 0 ? 'text-danger fw-bold' : (net < 0 ? 'text-success fw-bold' : '');
    return '<span class="' + cls + '">' + sgn(net) + '</span>';
};
window.renderHistAction = function (data, type, row) {
    const no = esc(data || (row && (row.adjustmentNo || row.no)));
    return '<button class="btn btn-sm btn-outline-danger py-0 px-2" title="Delete" type="button" onclick="deleteAdj(\'' + no + '\')"><i class="fas fa-trash-alt"></i></button>';
};

function renderHistory() {
    const b = state.bill;
    const list = state.history || [];
    const hcEl = qs('#histCount');
    if (hcEl) hcEl.textContent = b ? list.length : '';

    const prevCard = qs('#prevAdjustmentsCard');
    if (prevCard) {
        prevCard.style.display = b ? 'block' : 'none';
        prevCard.classList.remove('hidden');
    }

    const gridEl = $('#prev-adjustment-grid');
    if (gridEl.length) {
        if ($.fn.DataTable && $.fn.DataTable.isDataTable('#prev-adjustment-grid')) {
            const dt = gridEl.DataTable();
            dt.clear();
            const rows = list.map(a => {
                const net = (a.dn || 0) - (a.cn || 0);
                return {
                    adjNo: a.adjustmentNo || a.no,
                    date: a.date,
                    mode: a.mode,
                    type: a.type,
                    dn: a.dn || 0,
                    cn: a.cn || 0,
                    reason: a.reason || '',
                    vouchers: a.voucherNos || '',
                    net: net,
                    actions: a.adjustmentNo || a.no
                };
            });
            dt.rows.add(rows).draw();
        } else {
            const tbody = gridEl.find('tbody');
            if (tbody.length) {
                if (!list.length) {
                    tbody.html('<tr><td colspan="9" class="text-center text-muted py-3">' + (b ? 'No previous adjustments for this bill.' : 'Load a bill to see its adjustment history.') + '</td></tr>');
                } else {
                    tbody.html(list.map(a => {
                        const net = (a.dn || 0) - (a.cn || 0);
                        const netCls = net > 0 ? 'text-danger fw-bold' : (net < 0 ? 'text-success fw-bold' : '');
                        const no = esc(a.adjustmentNo || a.no);
                        const vNos = a.voucherNos ? '<small class="d-block text-muted mt-1">' + esc(a.voucherNos) + '</small>' : '';
                        return '<tr><td><b>' + no + '</b></td>' +
                            '<td class="text-center">' + dmy(a.date) + '</td>' +
                            '<td class="text-center">' + (a.mode === 'whole' ? 'Entire bill' : 'Head-wise') + '</td>' +
                            '<td class="text-center">' + typeBadge(a.type) + '</td>' +
                            '<td class="text-end">' + (a.dn ? fmt(a.dn) : '—') + '</td>' +
                            '<td class="text-end">' + (a.cn ? fmt(a.cn) : '—') + '</td>' +
                            '<td><span style="font-size:12px">' + esc(a.reason) + '</span>' + vNos + '</td>' +
                            '<td class="text-end ' + netCls + '">' + sgn(net) + '</td>' +
                            '<td class="text-center"><button class="btn btn-sm btn-outline-danger py-0 px-2" title="Delete" type="button" onclick="deleteAdj(\'' + no + '\')"><i class="fas fa-trash-alt"></i></button></td></tr>';
                    }).join(''));
                }
            }
        }
    }
}

// =========================================================================
// AJAX ACTIONS & DATA LOADING
// =========================================================================
function showView(v) {
    state.view = v;
    const vd = qs('#view-dash');
    const ve = qs('#view-entry');
    const nd = qs('#navDash');
    const ne = qs('#navEntry');

    if (vd) vd.style.display = (v === 'dash' ? 'block' : 'none');
    if (ve) ve.style.display = (v === 'entry' ? 'block' : 'none');
    if (nd) nd.classList.toggle('active', v === 'dash');
    if (ne) ne.classList.toggle('active', v === 'entry');

    if (v === 'dash') {
        fetchDashboard();
        setTimeout(function () {
            if ($.fn.DataTable && $.fn.DataTable.isDataTable('#bill-adjustment-grid')) {
                $('#bill-adjustment-grid').DataTable().columns.adjust().draw(false);
            }
        }, 80);
    } else {
        const bNoEl = qs('#billNo');
        if (!bNoEl || !bNoEl.value) {
            clearEntry();
        }
    }
    window.scrollTo({ top: 0, behavior: 'smooth' });
}

function openEntry(billNo) {
    showView('entry');
    if (billNo) {
        const bNoEl = qs('#billNo');
        if (bNoEl) bNoEl.value = billNo;
        loadBill();
    } else {
        clearEntry();
    }
}

function generateEstimatedAdjNo() {
    const now = new Date();
    const mm = String(now.getMonth() + 1).padStart(2, '0');
    const yy = String(now.getFullYear()).slice(-2);
    return 'ADJ_' + mm + yy + '_000001';
}

function clearEntry() {
    state.bill = null;
    state.rows = [];
    state.frows = [];
    state.erows = [];
    state.history = [];
    state.addedHids = new Set();

    qsa('.bp').forEach(e => {
        e.classList.add('hidden');
        e.style.display = 'none';
    });
    const pickHint = qs('#pickHint');
    if (pickHint) {
        pickHint.classList.remove('hidden');
        pickHint.style.display = '';
    }

    const adjNoEl = qs('#adjNo');
    const adjDateEl = qs('#adjDate');
    const billNoEl = qs('#billNo');
    const reasonEl = qs('#reason');
    const mHeadEl = qs('#mHead');
    const billInfoEl = qs('#billInfo');
    const linesBodyEl = qs('#linesBody');
    const linesTagEl = qs('#linesTag');
    const summaryEl = qs('#summary');
    const journalsEl = qs('#journals');

    if (adjNoEl) adjNoEl.value = generateEstimatedAdjNo();
    if (adjDateEl) adjDateEl.value = nowISO();
    if (billNoEl) billNoEl.value = '';
    if (reasonEl) reasonEl.value = '';
    if (mHeadEl) mHeadEl.checked = true;

    if (billInfoEl) {
        billInfoEl.className = 'text-muted';
        billInfoEl.innerHTML = 'No bill loaded. Enter a Bill No above and press Load.';
    }
    if (linesBodyEl) linesBodyEl.innerHTML = '<div class="empty">Load a bill to begin.</div>';
    if (linesTagEl) linesTagEl.textContent = '';
    const fieldsBody = qs('#fieldsBody');
    if (fieldsBody) fieldsBody.innerHTML = '';
    const chcBody = qs('#chcBody');
    if (chcBody) chcBody.innerHTML = '';
    const expBody = qs('#expBody');
    if (expBody) expBody.innerHTML = '';
    if (summaryEl) summaryEl.innerHTML = '<span class="text-muted small">No bill loaded.</span>';
    if (journalsEl) journalsEl.innerHTML = '<span class="text-muted small">Nothing to post yet.</span>';

    renderHistory();
    collapseBillInfo();
}

function loadBill() {
    const billNoEl = qs('#billNo');
    const billNo = (billNoEl ? billNoEl.value : '').trim();
    if (!billNo) {
        toast('Please enter or select a Bill No', true);
        return;
    }

    jQuery.ajax({
        url: '/BillAdjustment/GetBillContext',
        type: 'GET',
        data: { billNo: billNo },
        success: function (res) {
            if (!res || !res.success || !res.data) {
                toast(res && res.message ? res.message : 'Bill not found.', true);
                return;
            }

            const ctx = res.data;
            const hdr = ctx.header;

            state.bill = {
                no: hdr.billNo,
                date: hdr.billDate,
                branch: hdr.branch,
                service: hdr.serviceType,
                customer: hdr.customerName,
                address: hdr.customerAddress,
                job: hdr.jobNo,
                port: hdr.portName,
                dest: hdr.destination,
                be: hdr.beNo,
                beDate: hdr.beDate,
                inv: hdr.invNo,
                invDate: hdr.invDate,
                qty: hdr.quantity + ' ' + (hdr.qUnitType || ''),
                weight: hdr.docWeight + ' ' + (hdr.wUnitType || ''),
                docRecv: hdr.docRecvDate,
                delivery: hdr.deliveryDate,
                bdt: hdr.grossAmount,
                origAmount: hdr.grossAmount || hdr.totalCfBillAmount,
                mat: hdr.materialDescription || 'General Cargo'
            };

            if (ctx.availableHeads && ctx.availableHeads.length) {
                HEADS = mapRawHeads(ctx.availableHeads);
            }

            state.rows = (ctx.chcRows || []).map(r => {
                const matchH = HEADS.find(h => String(h.chcId) === String(r.chcId));
                const hName = r.name || (matchH ? matchH.name : '') || ('Head ' + r.hid);
                return {
                    hid: r.hid,
                    chcId: r.chcId,
                    name: hName,
                    group: r.group || (matchH ? matchH.group : 'Receiptable'),
                    rec: r.rec !== undefined ? r.rec : (matchH ? matchH.rec : true),
                    cur: Number(r.before || 0),
                    nw: Number(r.after || 0)
                };
            });

            if (!state.rows.length && HEADS.length) {
                state.rows = HEADS.map((h, i) => ({
                    hid: h.id || (i + 1),
                    chcId: h.chcId,
                    name: h.name,
                    group: h.group || 'Receiptable',
                    rec: h.rec !== false,
                    cur: 0,
                    nw: 0
                }));
            }

            state.history = ctx.history || [];
            state.addedHids = new Set();

            // Initialize ITC, CV & VAT rows
            if (ctx.fieldRows && ctx.fieldRows.length) {
                state.frows = ctx.fieldRows.map(f => ({
                    hid: f.hid,
                    fieldCode: f.fieldCode,
                    name: f.name,
                    cur: Number(f.cur || 0),
                    nw: Number(f.nw !== undefined ? f.nw : f.cur || 0)
                }));
            } else {
                state.frows = FIELDS.map(f => {
                    const cur = (ctx.fields && ctx.fields[f.id]) || 0;
                    return { hid: f.id, name: f.name, cur: cur, nw: cur };
                });
            }

            // Initialize Expenses in Detail rows
            if (ctx.expenseRows && ctx.expenseRows.length) {
                state.erows = ctx.expenseRows.map(e => {
                    const isDone = !!e.done;
                    return {
                        eid: e.eid,
                        expenseId: e.expenseId,
                        name: e.name,
                        rec: e.rec !== false,
                        amount: Number(e.amount || 0),
                        done: e.done || '',
                        wasIncluded: isDone,
                        incl: isDone || !!e.incl
                    };
                });
            } else {
                const expsData = ctx.expenses || {};
                state.erows = EXPS.map(e => {
                    const amt = expsData[e.id] || (e.rec ? 250 : 100);
                    return {
                        eid: e.id,
                        name: e.name,
                        rec: e.rec,
                        amount: amt,
                        done: '',
                        wasIncluded: false,
                        incl: false
                    };
                });
            }

            qsa('.bp').forEach(e => {
                e.classList.remove('hidden');
                e.style.display = '';
            });
            const pickHint = qs('#pickHint');
            if (pickHint) pickHint.style.display = 'none';

            const I = (l, v, c) => '<div class="' + (c || '') + '"><span title="' + esc(l) + '">' + esc(l) + '</span><b>' + (esc(v) || '—') + '</b></div>';

            const biEl = qs('#billInfo');
            if (biEl) {
                biEl.className = 'info';
                biEl.innerHTML =
                    I('Bill No', state.bill.no) +
                    I('Bill Date', dmy(state.bill.date)) +
                    I('Branch', state.bill.branch) +
                    I('Service Type', state.bill.service) +
                    I('Job No', state.bill.job) +
                    I('Customer', state.bill.customer, 'span-cust') +
                    I('Customer Address', state.bill.address, 'span-addr') +
                    I('Port', state.bill.port) +
                    I('Destination', state.bill.dest) +
                    I('B/E No', state.bill.be) +
                    I('B/E Date', dmy(state.bill.beDate)) +
                    I('Invoice No', state.bill.inv) +
                    I('Invoice Date', dmy(state.bill.invDate)) +
                    I('Doc Received', dmy(state.bill.docRecv)) +
                    I('Delivery Date', dmy(state.bill.delivery)) +
                    I('Quantity', state.bill.qty) +
                    I('Weight', state.bill.weight) +
                    I('Gross / Bill Amount', 'Tk. ' + fmt(state.bill.origAmount)) +
                    I('Current Amount (Net)', 'Tk. ' + fmt(curTotal())) +
                    I('Material Description', state.bill.mat, 'full');
            }

            renderLines();
            renderHistory();
            collapseBillInfo();
        },
        error: function (xhr) {
            toast('Failed to load bill context: ' + (xhr.responseJSON?.message || xhr.statusText), true);
        }
    });
}

function saveAdjustment() {
    if (state.isSaving) return;

    const b = state.bill;
    if (!b) {
        toast('Please load a bill first', true);
        return;
    }

    const billInfoCardEl = document.getElementById('billInfoCard');
    const invalidInsideSection2 = billInfoCardEl
        ? $(billInfoCardEl.querySelectorAll('.is-invalid, input:invalid, select:invalid, .field-validation-error'))
        : $();
    if (invalidInsideSection2.length) {
        expandBillInfo();
        invalidInsideSection2.first().focus();
        toast('Please correct the errors in Bill Information', true);
        return;
    }

    const adjDateEl = qs('#adjDate');
    const date = adjDateEl ? adjDateEl.value : '';
    if (!date) {
        toast('Adjustment date is required', true);
        return;
    }

    const lines = currentLines();
    if (!lines.length) {
        toast('Nothing to save – no changes entered.', true);
        return;
    }

    if ((mode() === 'head' && state.rows.some(r => r.nw < 0)) || state.frows.some(r => r.nw < 0)) {
        toast('Amounts cannot be negative', true);
        return;
    }

    const reasonEl = qs('#reason');
    const reason = (reasonEl ? reasonEl.value : '').trim();
    if (!reason) {
        toast('Please enter the reason for adjustment', true);
        if (reasonEl) reasonEl.focus();
        return;
    }

    state.isSaving = true;
    const saveBtn = $('#btnSaveAdjustment');
    const origHtml = saveBtn.html();
    saveBtn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin me-1"></i> Saving...');

    const dn = r2(lines.filter(l => l.diff > 0).reduce((x, l) => x + l.diff, 0));
    const cn = r2(lines.filter(l => l.diff < 0).reduce((x, l) => x - l.diff, 0));
    const net = r2(dn - cn);

    let adjType = 'Credit Note';
    if (dn > 0 && cn > 0) adjType = 'Debit Note & Credit Note';
    else if (dn > 0) adjType = 'Debit Note';

    const itcRow = state.frows.find(f => f.hid === 101 || f.fieldCode === 'ITC');
    const cvRow = state.frows.find(f => f.hid === 102 || f.fieldCode === 'CV');
    const vatCfRow = state.frows.find(f => f.hid === 103 || f.fieldCode === 'VAT_CF');
    const vatTrRow = state.frows.find(f => f.hid === 104 || f.fieldCode === 'VAT_TR');

    const itcAfter = itcRow ? Number(itcRow.nw || 0) : 0;
    const itcDiff = itcRow ? r2(itcRow.nw - itcRow.cur) : 0;

    const cvAfter = cvRow ? Number(cvRow.nw || 0) : 0;
    const cvDiff = cvRow ? r2(cvRow.nw - cvRow.cur) : 0;

    const vatCfAfter = vatCfRow ? Number(vatCfRow.nw || 0) : 0;
    const vatCfDiff = vatCfRow ? r2(vatCfRow.nw - vatCfRow.cur) : 0;

    const vatTrAfter = vatTrRow ? Number(vatTrRow.nw || 0) : 0;
    const vatTrDiff = vatTrRow ? r2(vatTrRow.nw - vatTrRow.cur) : 0;

    const chcDetails = lines.map((l, i) => ({
        chcId: l.chcId || String(l.hid || '0'),
        billHead: l.name,
        chcHeadDescription: l.name + (l.diff > 0 ? ' (Debit Note)' : ' (Credit Note)'),
        amount: Math.abs(l.diff),
        billAmount: Math.abs(l.diff),
        actualAmount: l.after,
        differentAmount: l.diff,
        isReceiptable: l.rec !== false,
        serialNo: i + 1
    }));

    const expenseDetails = state.erows.map(r => {
        const before = r.wasIncluded ? r.amount : 0;
        const after = r.incl ? r.amount : 0;
        const diff = r2(after - before);
        return {
            billNo: b.no,
            expenseHeadId: r.expenseId || String(r.eid),
            expenseHead: r.name,
            actualAmount: after,
            estimatedAmount: before,
            differentAmount: diff,
            isReceiptable: r.rec
        };
    }).filter(r => r.differentAmount !== 0);

    // TODO: journal entry disabled temporarily
    // const journals = buildJournals(b, lines, reason);
    const journals = [];

    const payload = {
        adjustmentNo: qs('#adjNo')?.value || '',
        billNo: b.no,
        adjustmentDate: date || nowISO(),
        adjustmentType: adjType,
        remarks: mode() === 'whole' ? 'whole' : 'head',
        notesReasonForCredit: reason,
        mode: mode(),
        lines: lines,
        chcDetails: chcDetails,
        details: chcDetails,
        expenseDetails: expenseDetails,
        journals: journals,

        // Section 3.1: Tax / Accounting fields
        inputTaxCreadit: itcAfter,
        itc: itcAfter,
        itcDiff: itcDiff,
        customValue: cvAfter,
        cv: cvAfter,
        cvDiff: cvDiff,
        vatCurrAccCf: vatCfAfter,
        vatCurrAccCfDiff: vatCfDiff,
        vatCurrAccTransport: vatTrAfter,
        vatCurrAccTransportDiff: vatTrDiff
    };

    jQuery.ajax({
        url: '/BillAdjustment/Save',
        type: 'POST',
        contentType: 'application/json',
        data: JSON.stringify(payload),
        success: function (res) {
            if (res && res.success) {
                toast(res.message || 'Adjustment saved successfully!');
                const rEl = qs('#reason');
                if (rEl) rEl.value = '';
                loadBill();
                fetchDashboard();
            } else {
                toast(res && res.message ? res.message : 'Failed to save adjustment.', true);
            }
        },
        error: function (xhr) {
            toast('Save failed: ' + (xhr.responseJSON?.message || xhr.statusText), true);
        },
        complete: function () {
            state.isSaving = false;
            saveBtn.prop('disabled', false).html(origHtml);
        }
    });
}

function deleteAdj(no) {
    if (!confirm('Are you sure you want to delete adjustment ' + no + '? Its associated journal vouchers will be removed.'))
        return;

    jQuery.ajax({
        url: '/BillAdjustment/Delete/' + encodeURIComponent(no),
        type: 'POST',
        success: function (res) {
            if (res && res.success) {
                toast('Adjustment ' + no + ' deleted successfully.');
                loadBill();
                fetchDashboard();
            } else {
                toast(res && res.message ? res.message : 'Delete failed.', true);
            }
        },
        error: function (xhr) {
            toast('Delete error: ' + (xhr.responseJSON?.message || xhr.statusText), true);
        }
    });
}

// =========================================================================
// CUSTOM GRID RENDERERS & DASHBOARD
// =========================================================================
window.gctlRenderers = window.gctlRenderers || {};

window.gctlRenderers.renderBillCell = function (data, type, row) {
    if (!row) return esc(data);
    return '<b>' + esc(row.billNo) + '</b><br><small class="text-muted">' + dmy(row.billDate) + '</small>';
};

window.gctlRenderers.renderJobCell = function (data, type, row) {
    if (!row) return esc(data);
    return '<span>' + esc(row.jobNo) + '</span><br><small class="text-muted">' + esc(row.mode) + '</small>';
};

window.gctlRenderers.renderCustomerCell = function (data, type, row) {
    if (!row) return esc(data);
    return '<span>' + esc(row.customerName) + '</span><br><small class="text-muted">' + esc(row.branchName) + '</small>';
};

window.gctlRenderers.renderAdjustedCell = function (data, type, row) {
    if (!row) return '—';
    var net = Number(row.adjustedNet || 0);
    if (!row.adjustmentCount && net === 0) return '—';
    var cls = net > 0 ? 'text-danger fw-bold' : (net < 0 ? 'text-success fw-bold' : 'text-muted');
    return '<span class="' + cls + '">' + sgn(net) + '</span>';
};

window.gctlRenderers.renderStatusBadge = function (data, type, row) {
    if (!row) return '';
    var badge = typeBadge(row.status);
    if (row.adjustmentCount > 1) {
        badge += '<br><small class="text-muted">' + row.adjustmentCount + ' adjustments</small>';
    }
    return badge;
};

window.gctlRenderers.renderActionBtn = function (data, type, row) {
    if (!row || !row.billNo) return '';
    return '<button class="btn btn-sm btn-primary py-0 px-2" type="button" onclick="openEntry(\'' + esc(row.billNo) + '\')">Adjust</button>';
};

function initGrid() {
    if ($.gctlGrid && $('#bill-adjustment-grid').length) {
        $.gctlGrid.initFromModel({
            gridId: 'bill-adjustment-grid',
            ajaxData: function (d) {
                var fFromEl = qs('#fFrom');
                var fToEl = qs('#fTo');
                var fBranchEl = qs('#fBranch');
                var fModeEl = qs('#fMode');
                var fCustEl = qs('#fCust');

                d.dateFrom = fFromEl ? fFromEl.value : '';
                d.dateTo = fToEl ? fToEl.value : '';
                d.branch = fBranchEl ? fBranchEl.value : '';
                d.mode = fModeEl ? fModeEl.value : '';
                d.customer = fCustEl ? fCustEl.value : '';
            },
            onLoaded: function (json) {
                if (!json) return;
                var k = json.kpis || json.KPIs || {};

                var kpiTotalEl = qs('#kpiTotal');
                var kpiAdjustedEl = qs('#kpiAdjusted');
                var kpiDnEl = qs('#kpiDn');
                var kpiCnEl = qs('#kpiCn');
                var kpiNetEl = qs('#kpiNet');
                var billListEl = qs('#billList');

                var totBills = k.totalBillsInRange ?? k.TotalBillsInRange ?? (json.data ? json.data.length : 0);
                var adjBills = k.adjustedBillsCount ?? k.AdjustedBillsCount ?? 0;
                var totDn = k.totalDebitNotes ?? k.TotalDebitNotes ?? 0;
                var totCn = k.totalCreditNotes ?? k.TotalCreditNotes ?? 0;
                var netAmt = k.netAdjustmentAmount ?? k.NetAdjustmentAmount ?? 0;

                if (kpiTotalEl) kpiTotalEl.textContent = totBills;
                if (kpiAdjustedEl) kpiAdjustedEl.textContent = adjBills;
                if (kpiDnEl) kpiDnEl.textContent = fmt(totDn);
                if (kpiCnEl) kpiCnEl.textContent = fmt(totCn);
                if (kpiNetEl) kpiNetEl.textContent = sgn(netAmt);

                populateSelectIfEmpty('#fBranch', json.branches, 'All Branches');
                populateSelectIfEmpty('#fMode', json.modes, 'All Modes');
                populateSelectIfEmpty('#fCust', json.customers, 'All Customers');

                var rows = json.data || json.rows || [];
                if (billListEl && rows.length) {
                    billListEl.innerHTML = rows.map(b => '<option value="' + esc(b.billNo) + '">' + esc(b.customerName) + '</option>').join('');
                }

                state.allBills = rows;
            }
        });
    }

    if ($.gctlGrid && $('#prev-adjustment-grid').length && (!$.fn.DataTable || !$.fn.DataTable.isDataTable('#prev-adjustment-grid'))) {
        $.gctlGrid.initFromModel({
            gridId: 'prev-adjustment-grid'
        });
    }
}

function fetchDashboard() {
    if ($.gctlGrid && $.fn.DataTable && $.fn.DataTable.isDataTable('#bill-adjustment-grid')) {
        $.gctlGrid.reload('bill-adjustment-grid');
    }
}

function populateSelectIfEmpty(selector, list, defaultText) {
    const el = qs(selector);
    if (el && el.options.length <= 1 && list && list.length) {
        let h = '<option value="">' + defaultText + '</option>';
        list.forEach(item => {
            h += '<option value="' + esc(item) + '">' + esc(item) + '</option>';
        });
        el.innerHTML = h;
    }
}

function resetFilters() {
    const fFromEl = qs('#fFrom');
    const fToEl = qs('#fTo');
    const fBranchEl = qs('#fBranch');
    const fModeEl = qs('#fMode');
    const fCustEl = qs('#fCust');

    const today = new Date();
    const d3m = new Date();
    d3m.setMonth(d3m.getMonth() - 3);

    const padZero = n => String(n).padStart(2, '0');
    const fmtD = d => padZero(d.getDate()) + '/' + padZero(d.getMonth() + 1) + '/' + d.getFullYear();

    if (fFromEl) fFromEl.value = fmtD(d3m);
    if (fToEl) fToEl.value = fmtD(today);
    if (fBranchEl) fBranchEl.value = '';
    if (fModeEl) fModeEl.value = '';
    if (fCustEl) fCustEl.value = '';
    const fQuickRangeEl = qs('#fQuickRange');
    if (fQuickRangeEl) fQuickRangeEl.value = '3m';

    fetchDashboard();
}

function onQuickRangeChange(val) {
    const today = new Date();
    let from = new Date();

    switch (val) {
        case 'today':
            from = new Date();
            break;
        case '7d':
            from.setDate(today.getDate() - 7);
            break;
        case '30d':
            from.setDate(today.getDate() - 30);
            break;
        case 'this_month':
            from = new Date(today.getFullYear(), today.getMonth(), 1);
            break;
        case 'last_month':
            from = new Date(today.getFullYear(), today.getMonth() - 1, 1);
            const toLast = new Date(today.getFullYear(), today.getMonth(), 0);
            setFilterDates(from, toLast);
            fetchDashboard();
            return;
        case '3m':
            from.setMonth(today.getMonth() - 3);
            break;
        case '6m':
            from.setMonth(today.getMonth() - 6);
            break;
        case '1y':
            from.setFullYear(today.getFullYear() - 1);
            break;
        default:
            return;
    }
    setFilterDates(from, today);
    fetchDashboard();
}

function setFilterDates(fromDate, toDate) {
    const padZero = n => String(n).padStart(2, '0');
    const fmtD = d => padZero(d.getDate()) + '/' + padZero(d.getMonth() + 1) + '/' + d.getFullYear();
    const fFromEl = qs('#fFrom');
    const fToEl = qs('#fTo');
    if (fFromEl) fFromEl.value = fmtD(fromDate);
    if (fToEl) fToEl.value = fmtD(toDate);
}

function exportReport(kind) {
    const rows = state.allBills || [];
    const fFromEl = qs('#fFrom');
    const fToEl = qs('#fTo');
    const fBranchEl = qs('#fBranch');
    const fCustEl = qs('#fCust');

    const flt = 'Date: ' + dmy(fFromEl ? fFromEl.value : '') + ' to ' + dmy(fToEl ? fToEl.value : '') +
        ' · Branch: ' + (fBranchEl ? fBranchEl.value || 'All' : 'All') +
        ' · Customer: ' + (fCustEl ? fCustEl.value || 'All' : 'All');

    let tD = 0, tC = 0;

    const body = rows.map(b => {
        if (b.status === 'DN' || b.status === 'DN+CN') tD += Math.max(0, b.adjustedNet);
        if (b.status === 'CN' || b.status === 'DN+CN') tC += Math.max(0, -b.adjustedNet);
        return '<tr><td>' + esc(b.billNo) + '</td><td>' + dmy(b.billDate) + '</td><td>' + esc(b.jobNo) + '</td><td>' + esc(b.mode) + '</td><td>' + esc(b.customerName) + '</td><td>' + esc(b.branchName) + '</td><td class="text-end">' + fmt(b.billAmount) + '</td><td class="text-end">' + fmt(b.adjustedNet > 0 ? b.adjustedNet : 0) + '</td><td class="text-end">' + fmt(b.adjustedNet < 0 ? -b.adjustedNet : 0) + '</td><td class="text-end">' + fmt(b.currentAmount) + '</td></tr>';
    }).join('');

    const html = '<h4>Swift Logistic Services Ltd</h4><h6 class="text-muted">Bill Adjustment Report</h6><div class="small text-muted mb-3">' + esc(flt) + '</div>' +
        '<table class="table table-sm table-bordered"><thead><tr class="table-light"><th>Bill No</th><th>Date</th><th>Job No</th><th>Mode</th><th>Customer</th><th>Branch</th><th class="text-end">Bill Amt</th><th class="text-end">Debit Note</th><th class="text-end">Credit Note</th><th class="text-end">Current</th></tr></thead><tbody>' + body +
        '</tbody><tfoot><tr class="table-light fw-bold"><td colspan="6">Total (' + rows.length + ' bills)</td><td class="text-end"></td><td class="text-end">' + fmt(tD) + '</td><td class="text-end">' + fmt(tC) + '</td><td></td></tr></tfoot></table>' +
        '<div class="text-muted small mt-2">Generated ' + dmy(nowISO()) + '</div>';

    if (kind === 'excel') {
        const fullHtml = '<html><head><meta charset="utf-8"></head><body>' + html + '</body></html>';
        const a = document.createElement('a');
        a.href = URL.createObjectURL(new Blob(['\ufeff' + fullHtml], { type: 'application/vnd.ms-excel' }));
        a.download = 'Bill_Adjustment_Report_' + nowISO() + '.xls';
        document.body.appendChild(a);
        a.click();
        a.remove();
        toast('Excel file downloaded');
        return;
    }

    openModal(html);

    if (kind === 'pdf') {
        setTimeout(function () {
            toast('In the print dialog, select "Save as PDF"');
            window.print();
        }, 400);
    }
}

function printEntry() {
    const b = state.bill;
    if (!b) {
        toast('Load a bill first', true);
        return;
    }

    const lines = currentLines();
    const reasonEl = qs('#reason');
    const reason = reasonEl ? reasonEl.value : '';
    const j = buildJournals(b, lines, reason);
    const adjDateEl = qs('#adjDate');
    const date = (adjDateEl ? adjDateEl.value : '') || nowISO();

    if (!lines.length) {
        toast('Nothing to print – no changes entered', true);
        return;
    }

    const adjNoEl = qs('#adjNo');
    const printHtml = '<h4>Swift Logistic Services Ltd</h4><h6>Bill Adjustment – ' + j.map(x => x.kind === 'DN' ? 'Debit Note' : 'Credit Note').join(' &amp; ') + '</h6>' +
        '<div class="text-muted small mb-3">Adj. No: ' + esc(adjNoEl ? adjNoEl.value : '') + ' · Date: ' + dmy(date) + ' · Bill: ' + esc(b.no) + ' (' + dmy(b.date) + ') · Job: ' + esc(b.job) + '<br>Customer: ' + esc(b.customer) + '</div>' +
        '<table class="table table-sm table-bordered"><thead><tr class="table-light"><th>Head</th><th class="text-end">Before</th><th class="text-end">After</th><th class="text-end">Difference</th><th>Note</th></tr></thead><tbody>' +
        lines.map(l => '<tr><td>' + esc(l.name) + '</td><td class="text-end">' + fmt(l.before) + '</td><td class="text-end">' + fmt(l.after) + '</td><td class="text-end">' + sgn(l.diff) + '</td><td>' + (l.diff > 0 ? 'Debit Note' : 'Credit Note') + '</td></tr>').join('') + '</tbody></table>' +
        '<div class="mt-3">' + j.map(x => jvHTML(x, date, true)).join('') + '</div>' +
        '<p class="mt-3"><b>Reason:</b> ' + esc(reason || '—') + '</p><div style="margin-top:40px;display:flex;justify-content:space-between"><span>Prepared by ______________</span><span>Authorised Signatory ______________</span></div>';

    openModal(printHtml);
}

function openModal(html) {
    const mb = qs('#modalBody');
    if (mb) mb.innerHTML = html;
    const m = qs('#modal');
    if (m && window.bootstrap && typeof window.bootstrap.Modal === 'function') {
        const inst = bootstrap.Modal.getOrCreateInstance(m);
        inst.show();
    }
}

function closeModal() {
    const m = qs('#modal');
    if (m && window.bootstrap && typeof window.bootstrap.Modal === 'function') {
        const inst = bootstrap.Modal.getInstance(m);
        if (inst) inst.hide();
    }
}

// Expose action functions to global window
window.showView = showView;
window.openEntry = openEntry;
window.clearEntry = clearEntry;
window.loadBill = loadBill;
window.saveAdjustment = saveAdjustment;
window.deleteAdj = deleteAdj;
window.printEntry = printEntry;
window.openModal = openModal;
window.closeModal = closeModal;
window.resetFilters = resetFilters;
window.exportReport = exportReport;
window.initGrid = initGrid;
window.fetchDashboard = fetchDashboard;
window.generateEstimatedAdjNo = generateEstimatedAdjNo;
window.addHead = addHead;
window.rowChange = rowChange;
window.fieldChange = fieldChange;
window.expIncl = expIncl;
window.wholeFromNew = wholeFromNew;
window.wholeFromDiff = wholeFromDiff;
window.onQuickRangeChange = onQuickRangeChange;
window.toggleBillInfo = toggleBillInfo;
window.expandBillInfo = expandBillInfo;
window.collapseBillInfo = collapseBillInfo;
window.initAddHeadDropdown = initAddHeadDropdown;
window.initWHeadDropdown = initWHeadDropdown;

// =========================================================================
// INITIALIZATION
// =========================================================================
document.addEventListener('DOMContentLoaded', function () {
    // Connect Toolbar buttons
    const btnSave = qs('#btnSaveAdjustment');
    if (btnSave) btnSave.addEventListener('click', saveAdjustment);
    const btnClear = qs('#btnClearEntry');
    if (btnClear) btnClear.addEventListener('click', clearEntry);
    const btnPrint = qs('#btnPrintEntry');
    if (btnPrint) btnPrint.addEventListener('click', printEntry);

    // Wire mode change
    qsa('input[name=amode]').forEach(r => {
        r.addEventListener('change', () => {
            if (state.bill) {
                renderLines();
                recalc();
            }
        });
    });

    // Wire bill search enter key
    const billNoEl = qs('#billNo');
    if (billNoEl) {
        billNoEl.addEventListener('keydown', e => {
            if (e.key === 'Enter') {
                e.preventDefault();
                loadBill();
            }
        });
    }

    // Wire reason & date inputs
    ['#reason', '#adjDate'].forEach(id => {
        const el = qs(id);
        if (el) {
            el.addEventListener('input', () => {
                if (state.bill) recalc();
            });
        }
    });

    // Filters event listeners
    ['#fFrom', '#fTo', '#fBranch', '#fMode', '#fCust'].forEach(id => {
        const el = qs(id);
        if (el) {
            el.addEventListener('change', () => {
                fetchDashboard();
            });
        }
    });

    // Set initial date filter values
    const fFromEl = qs('#fFrom');
    const fToEl = qs('#fTo');
    const padZero = n => String(n).padStart(2, '0');
    if (fFromEl && !fFromEl.value) {
        const d3m = new Date();
        d3m.setMonth(d3m.getMonth() - 3);
        fFromEl.value = padZero(d3m.getDate()) + '/' + padZero(d3m.getMonth() + 1) + '/' + d3m.getFullYear();
    }
    if (fToEl && !fToEl.value) {
        const today = new Date();
        fToEl.value = padZero(today.getDate()) + '/' + padZero(today.getMonth() + 1) + '/' + today.getFullYear();
    }

    initGrid();
    clearEntry();
    fetchChargeHeads();
});
