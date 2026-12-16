(function () {
    const seed = JSON.parse(document.getElementById('wizardSeedData').textContent);

    const state = {
        mode: seed.mode || 'create',
        originalName: seed.originalName || null,
        definition: {
            name: (seed.definition && seed.definition.name) || '',
            displayName: (seed.definition && seed.definition.displayName) || '',
            period: (seed.definition && seed.definition.period) || null,
            start: (seed.definition && seed.definition.start) || '',
            segments: Array.isArray(seed.definition && seed.definition.segments)
                ? seed.definition.segments
                : []
        },
        currentStep: 1,
        selectedSegmentIndex: -1,
        drawerMode: null, // 'literal' | 'date' | 'field' | 'disk' | null
        editingIndex: -1, // -1 means adding new
        catalog: { disks: [], valueSources: [], periods: [], previewDate: '20261106' },
        selectedFieldSource: null,
        valueQuery: { keyword: '', skip: 0, take: 3, totalCount: 0 },
        customSymbols: ['甲', '乙', '丙'],
        lastValidation: null,
        isDirty: false,
        pendingLeaveUrl: '/Dispensers'
    };

    const $ = (id) => document.getElementById(id);
    const stepPanels = [1, 2, 3, 4].map(n => $(`stepPanel${n}`));
    const stepPills = Array.from(document.querySelectorAll('.step-pill'));

    function markDirty() {
        state.isDirty = true;
        state.lastValidation = null;
        if (state.currentStep === 4) {
            $('openSaveConfirmBtn').disabled = true;
        }
    }

    function escapeHtml(str) {
        return String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    async function loadCatalog() {
        const res = await fetch('/api/dispensers/catalog');
        if (res.ok) {
            state.catalog = await res.json();
            renderRuleSummary();
        }
    }

    function sourceDisplayName(source) {
        const found = (state.catalog.valueSources || []).find(v => v.name === source);
        return found && found.displayName ? found.displayName : source;
    }

    // ---------- Step navigation ----------
    function goToStep(step) {
        syncStep1Inputs();
        syncStep3Inputs();

        state.currentStep = step;
        stepPanels.forEach((p, idx) => p.classList.toggle('hidden', idx + 1 !== step));
        stepPills.forEach(pill => pill.classList.toggle('active', Number(pill.dataset.step) === step));

        if (step === 2) {
            renderSegmentTable();
            updateSketchPreview();
        } else if (step === 3) {
            renderSplitCheckboxes();
            renderRuleSummary();
        } else if (step === 4) {
            runValidation();
        }
    }

    stepPills.forEach(pill => {
        pill.addEventListener('click', () => goToStep(Number(pill.dataset.step)));
    });
    $('toStep2Btn').addEventListener('click', () => goToStep(2));
    $('backToStep1Btn').addEventListener('click', () => goToStep(1));
    $('toStep3Btn').addEventListener('click', () => goToStep(3));
    $('backToStep2Btn').addEventListener('click', () => goToStep(2));
    $('toStep4Btn').addEventListener('click', () => goToStep(4));
    $('backToStep3Btn').addEventListener('click', () => goToStep(3));

    // ---------- Step 1 ----------
    function syncStep1Inputs() {
        state.definition.name = $('wizName').value.trim();
        const disp = $('wizDisplayName').value.trim();
        state.definition.displayName = disp === '' ? null : disp;
    }

    $('wizName').value = state.definition.name;
    $('wizDisplayName').value = state.definition.displayName || '';

    let nameCheckTimer = null;
    $('wizName').addEventListener('input', () => {
        markDirty();
        if (state.mode !== 'create') return;
        clearTimeout(nameCheckTimer);
        nameCheckTimer = setTimeout(checkDuplicateName, 260);
    });
    $('wizDisplayName').addEventListener('input', markDirty);

    async function checkDuplicateName() {
        const name = $('wizName').value.trim();
        const alertBox = $('wizNameAlert');
        if (!name || state.mode !== 'create') {
            alertBox.classList.add('hidden');
            return;
        }
        const res = await fetch(`/api/dispensers/check-name/${encodeURIComponent(name)}`);
        if (!res.ok) return;
        const info = await res.json();
        if (info.exists) {
            const actionHref = `/Dispensers/Details/${encodeURIComponent(name)}`;
            alertBox.innerHTML = `系統已有「${escapeHtml(info.displayName)}」（${escapeHtml(info.originLabel)}）。建議前往 <a href="${actionHref}">詳細頁</a> 選擇「建立覆寫」或「編輯」。`;
            alertBox.classList.remove('hidden');
        } else {
            alertBox.classList.add('hidden');
        }
    }

    const presetBtn = $('loadSamplePresetBtn');
    if (presetBtn) {
        presetBtn.addEventListener('click', () => {
            state.definition = {
                name: 'work-order',
                displayName: '工單',
                period: 'day',
                start: 'A001',
                segments: [
                    { type: 'date', format: 'yyyyMMdd' },
                    { type: 'literal', text: '-' },
                    { type: 'field', source: 'plant', inKey: false },
                    { type: 'literal', text: '-' },
                    { type: 'field', source: 'machine', inKey: true },
                    { type: 'literal', text: '-' },
                    { type: 'disk', kind: 'alpha' },
                    { type: 'disk', kind: 'digit' },
                    { type: 'disk', kind: 'digit' },
                    { type: 'disk', kind: 'digit' }
                ]
            };
            $('wizName').value = state.definition.name;
            $('wizDisplayName').value = state.definition.displayName;
            $('wizPeriod').value = state.definition.period;
            $('wizStart').value = state.definition.start;
            markDirty();
            checkDuplicateName();
        });
    }

    // ---------- Step 2: Segments & Drawer ----------
    function segmentKindLabel(seg) {
        switch (seg.type) {
            case 'literal': return '固定文字';
            case 'date': return '日期';
            case 'field': return '欄位';
            case 'disk':
                if (seg.kind === 'alpha') return '英文盤';
                if (seg.kind === 'custom') return '自訂盤';
                return '數字盤';
            default: return seg.type;
        }
    }

    function segmentContentLabel(seg) {
        switch (seg.type) {
            case 'literal': return seg.text;
            case 'date': return seg.format;
            case 'field': return `${sourceDisplayName(seg.source)} (${seg.source})${seg.inKey ? ' [分開計數]' : ''}`;
            case 'disk':
                if (seg.kind === 'alpha') return 'A–Z (26)';
                if (seg.kind === 'custom') return (seg.symbols || []).join(' / ');
                return '0–9 (10)';
            default: return '';
        }
    }

    function summarizeSegmentsUi() {
        const segs = state.definition.segments;
        if (!segs.length) return '尚未設定片段';
        const parts = [];
        for (let i = 0; i < segs.length; i++) {
            const s = segs[i];
            if (s.type === 'date') parts.push('日期');
            else if (s.type === 'literal') parts.push(s.text === '-' ? '－' : `「${s.text}」`);
            else if (s.type === 'field') parts.push(sourceDisplayName(s.source));
            else if (s.type === 'disk' && s.kind === 'digit') {
                let cnt = 1;
                while (i + 1 < segs.length && segs[i + 1].type === 'disk' && segs[i + 1].kind === 'digit') {
                    cnt++;
                    i++;
                }
                parts.push(`${cnt} 位數字`);
            } else if (s.type === 'disk' && s.kind === 'alpha') parts.push('英文盤');
            else if (s.type === 'disk') parts.push(`自訂盤(${(s.symbols || []).length})`);
        }
        return parts.join(' ');
    }

    function updateSketchPreview() {
        $('step2SummaryText').textContent = summarizeSegmentsUi();
        $('sketchSummary').textContent = summarizeSegmentsUi();

        const segs = state.definition.segments;
        if (!segs.length) {
            $('sketchCode').textContent = '（請於左側新增片段）';
            return;
        }

        const startText = (state.definition.start || '').trim();
        let diskChars = '';
        const preview = segs.map(s => {
            if (s.type === 'literal') return s.text;
            if (s.type === 'date') {
                if (s.format === 'yyyyMM') return state.catalog.previewDate.slice(0, 6);
                if (s.format === 'yyyy') return state.catalog.previewDate.slice(0, 4);
                return state.catalog.previewDate;
            }
            if (s.type === 'field') return sourceDisplayName(s.source);
            if (s.type === 'disk') {
                if (s.kind === 'alpha') { diskChars += 'A'; return 'A'; }
                if (s.kind === 'custom') { const first = (s.symbols && s.symbols[0]) || '?'; diskChars += first; return first; }
                diskChars += '0';
                return '0';
            }
            return '';
        });

        if (startText && diskChars) {
            $('sketchCode').textContent = preview.join('').replace(diskChars, startText);
        } else {
            $('sketchCode').textContent = preview.join('');
        }
    }

    function renderSegmentTable() {
        const tbody = $('segmentTableBody');
        const segs = state.definition.segments;
        if (!segs.length) {
            tbody.innerHTML = '<tr><td colspan="4" style="color: var(--muted); text-align: center;">尚未加入任何片段，請點擊上方「+ 新增片段」。</td></tr>';
            updateSketchPreview();
            return;
        }

        tbody.innerHTML = segs.map((seg, idx) => `
            <tr class="${state.selectedSegmentIndex === idx ? 'selected' : ''}">
                <td class="mono">${String(idx + 1).padStart(2, '0')}</td>
                <td>${escapeHtml(segmentKindLabel(seg))}</td>
                <td class="mono">${escapeHtml(segmentContentLabel(seg))}</td>
                <td>
                    <button type="button" class="btn-link" onclick="window.__seqWiz.moveSeg(${idx}, -1)" ${idx === 0 ? 'disabled' : ''}>上移</button>
                    <button type="button" class="btn-link" onclick="window.__seqWiz.moveSeg(${idx}, 1)" ${idx === segs.length - 1 ? 'disabled' : ''}>下移</button>
                    <button type="button" class="btn-link" onclick="window.__seqWiz.editSeg(${idx})">編輯</button>
                    <button type="button" class="btn-link danger" onclick="window.__seqWiz.removeSeg(${idx})">移除</button>
                </td>
            </tr>
        `).join('');

        updateSketchPreview();
    }

    window.__seqWiz = {
        moveSeg(idx, delta) {
            const target = idx + delta;
            const segs = state.definition.segments;
            if (target < 0 || target >= segs.length) return;
            [segs[idx], segs[target]] = [segs[target], segs[idx]];
            state.selectedSegmentIndex = target;
            markDirty();
            renderSegmentTable();
        },
        editSeg(idx) {
            state.selectedSegmentIndex = idx;
            const seg = state.definition.segments[idx];
            openDrawer(seg.type, idx, seg);
            renderSegmentTable();
        },
        removeSeg(idx) {
            state.definition.segments.splice(idx, 1);
            if (state.editingIndex === idx) closeDrawer();
            state.selectedSegmentIndex = -1;
            markDirty();
            renderSegmentTable();
        }
    };

    function showDrawerSection(sectionId) {
        ['drawerPreview', 'drawerLiteral', 'drawerDate', 'drawerField', 'drawerDisk'].forEach(id => {
            $(id).classList.toggle('hidden', id !== sectionId);
        });
    }

    function closeDrawer() {
        state.drawerMode = null;
        state.editingIndex = -1;
        showDrawerSection('drawerPreview');
        updateSketchPreview();
    }

    document.querySelectorAll('.js-drawer-cancel').forEach(btn => btn.addEventListener('click', closeDrawer));

    document.querySelectorAll('[data-add-seg]').forEach(btn => {
        btn.addEventListener('click', () => openDrawer(btn.dataset.addSeg, -1, null));
    });

    function openDrawer(type, index, existing) {
        state.drawerMode = type;
        state.editingIndex = index;

        if (type === 'literal') {
            $('litTextInput').value = existing ? existing.text : '-';
            showDrawerSection('drawerLiteral');
        } else if (type === 'date') {
            const fmt = existing ? existing.format : 'yyyyMMdd';
            const presets = ['yyyyMMdd', 'yyyyMM', 'yyyy', 'yyMM'];
            $('datePresetSelect').value = presets.includes(fmt) ? fmt : '_custom';
            $('dateFormatInput').value = fmt;
            showDrawerSection('drawerDate');
        } else if (type === 'field') {
            state.selectedFieldSource = existing ? existing.source : null;
            renderValueSourceTable();
            if (state.selectedFieldSource) {
                selectValueSource(state.selectedFieldSource);
            } else {
                $('valueSourceDetailBox').classList.add('hidden');
                $('applyFieldBtn').disabled = true;
            }
            showDrawerSection('drawerField');
        } else if (type === 'disk') {
            const kind = existing ? existing.kind : 'digit';
            $('diskKindSelect').value = kind;
            $('diskDigitCountGroup').classList.toggle('hidden', kind !== 'digit' || index >= 0);
            $('diskRepeatInput').value = '1';
            state.customSymbols = existing && existing.symbols && existing.symbols.length
                ? [...existing.symbols]
                : ['甲', '乙', '丙'];
            toggleDiskKindSections(kind);
            showDrawerSection('drawerDisk');
        }
    }

    // Literal apply
    $('applyLiteralBtn').addEventListener('click', () => {
        const text = $('litTextInput').value;
        if (!text) return alert('固定文字不可為空。');
        const seg = { type: 'literal', text };
        saveSegmentFromDrawer(seg);
    });

    // Date presets & apply
    $('datePresetSelect').addEventListener('change', () => {
        const val = $('datePresetSelect').value;
        if (val !== '_custom') {
            $('dateFormatInput').value = val;
        }
    });
    $('applyDateBtn').addEventListener('click', () => {
        const format = $('dateFormatInput').value.trim();
        if (!format) return alert('請輸入日期格式。');
        saveSegmentFromDrawer({ type: 'date', format });
    });

    // Field source selection & lookup
    function renderValueSourceTable() {
        const tbody = $('valueSourceTableBody');
        const sources = state.catalog.valueSources || [];
        tbody.innerHTML = sources.map(s => `
            <tr class="${state.selectedFieldSource === s.name ? 'selected' : ''}" style="cursor: pointer;" data-src="${escapeHtml(s.name)}">
                <td><strong>${escapeHtml(s.displayName || s.name)}</strong> / <span class="mono">${escapeHtml(s.name)}</span></td>
                <td>${s.kind === 'codeSet' ? '代碼表' : '情境值'}</td>
                <td>${s.isListable ? '是' : '否'}</td>
            </tr>
        `).join('');

        tbody.querySelectorAll('tr[data-src]').forEach(row => {
            row.addEventListener('click', () => selectValueSource(row.dataset.src));
        });
    }

    async function selectValueSource(name) {
        state.selectedFieldSource = name;
        state.valueQuery = { keyword: '', skip: 0, take: 3, totalCount: 0 };
        $('valueSearchInput').value = '';
        renderValueSourceTable();

        const info = (state.catalog.valueSources || []).find(s => s.name === name);
        $('selectedSourceTitle').textContent = `${info.displayName || info.name} (${info.name})`;
        $('selectedSourceKind').textContent = info.kind === 'codeSet' ? '代碼表' : '情境值';
        $('valueSourceDetailBox').classList.remove('hidden');
        $('applyFieldBtn').disabled = false;

        if (info.isListable) {
            $('listableValuesSection').classList.remove('hidden');
            $('nonListableNotice').classList.add('hidden');
            await fetchValuePage();
        } else {
            $('listableValuesSection').classList.add('hidden');
            $('nonListableNotice').classList.remove('hidden');
        }
    }

    async function fetchValuePage() {
        if (!state.selectedFieldSource) return;
        const { keyword, skip, take } = state.valueQuery;
        const res = await fetch(`/api/dispensers/values/${encodeURIComponent(state.selectedFieldSource)}?keyword=${encodeURIComponent(keyword)}&skip=${skip}&take=${take}`);
        if (!res.ok) return;
        const data = await res.json();
        state.valueQuery.totalCount = data.totalCount;

        const tbody = $('valueItemsTableBody');
        if (!data.items.length) {
            tbody.innerHTML = '<tr><td colspan="3" style="color: var(--muted);">查無符合的合法值</td></tr>';
        } else {
            tbody.innerHTML = data.items.map(i => `
                <tr>
                    <td class="mono">${escapeHtml(i.text)}</td>
                    <td class="mono">${escapeHtml(i.key)}</td>
                    <td>${escapeHtml(i.displayName || '')}</td>
                </tr>
            `).join('');
        }

        const pageNo = Math.floor(skip / take) + 1;
        const totalPages = Math.max(1, Math.ceil(data.totalCount / take));
        $('valuePageInfo').textContent = `第 ${pageNo} / ${totalPages} 頁（共 ${data.totalCount} 筆）`;
        $('valuePrevBtn').disabled = skip <= 0;
        $('valueNextBtn').disabled = skip + take >= data.totalCount;
    }

    $('valueSearchBtn').addEventListener('click', () => {
        state.valueQuery.keyword = $('valueSearchInput').value.trim();
        state.valueQuery.skip = 0;
        fetchValuePage();
    });
    $('valuePrevBtn').addEventListener('click', () => {
        state.valueQuery.skip = Math.max(0, state.valueQuery.skip - state.valueQuery.take);
        fetchValuePage();
    });
    $('valueNextBtn').addEventListener('click', () => {
        state.valueQuery.skip += state.valueQuery.take;
        fetchValuePage();
    });
    $('applyFieldBtn').addEventListener('click', () => {
        if (!state.selectedFieldSource) return;
        const existingSeg = state.definition.segments.find(s => s.type === 'field' && s.source === state.selectedFieldSource);
        const inKey = existingSeg ? !!existingSeg.inKey : false;
        saveSegmentFromDrawer({ type: 'field', source: state.selectedFieldSource, inKey });
    });

    // Disk editor
    function toggleDiskKindSections(kind) {
        $('diskCustomSection').classList.toggle('hidden', kind !== 'custom');
        $('diskDigitCountGroup').classList.toggle('hidden', kind !== 'digit' || state.editingIndex >= 0);
        if (kind === 'custom') renderCustomSymbols();
    }

    $('diskKindSelect').addEventListener('change', () => {
        toggleDiskKindSections($('diskKindSelect').value);
    });

    function renderCustomSymbols() {
        const tbody = $('customSymbolsBody');
        tbody.innerHTML = state.customSymbols.map((sym, idx) => `
            <tr>
                <td class="mono">${idx + 1}</td>
                <td><input class="form-control mono" style="padding: 4px 8px;" value="${escapeHtml(sym)}" data-sym-idx="${idx}" /></td>
                <td>
                    <button type="button" class="btn-link" onclick="window.__seqSym.move(${idx}, -1)" ${idx === 0 ? 'disabled' : ''}>上移</button>
                    <button type="button" class="btn-link" onclick="window.__seqSym.move(${idx}, 1)" ${idx === state.customSymbols.length - 1 ? 'disabled' : ''}>下移</button>
                    <button type="button" class="btn-link danger" onclick="window.__seqSym.remove(${idx})">移除</button>
                </td>
            </tr>
        `).join('');

        tbody.querySelectorAll('input[data-sym-idx]').forEach(inp => {
            inp.addEventListener('input', () => {
                state.customSymbols[Number(inp.dataset.symIdx)] = inp.value;
                updateCustomDiskExample();
            });
        });

        updateCustomDiskExample();
    }

    function updateCustomDiskExample() {
        const s0 = state.customSymbols[0] || '?';
        const s1 = state.customSymbols[1] || s0;
        $('customDiskExample').textContent = `PK-${s0}01, PK-${s0}02 ... PK-${s0}99 -> PK-${s1}00`;
    }

    window.__seqSym = {
        move(idx, delta) {
            const target = idx + delta;
            if (target < 0 || target >= state.customSymbols.length) return;
            [state.customSymbols[idx], state.customSymbols[target]] = [state.customSymbols[target], state.customSymbols[idx]];
            renderCustomSymbols();
        },
        remove(idx) {
            if (state.customSymbols.length <= 1) return;
            state.customSymbols.splice(idx, 1);
            renderCustomSymbols();
        }
    };

    $('addCustomSymbolBtn').addEventListener('click', () => {
        state.customSymbols.push('');
        renderCustomSymbols();
    });

    $('applyDiskBtn').addEventListener('click', () => {
        const kind = $('diskKindSelect').value;
        if (kind === 'digit' && state.editingIndex < 0) {
            const repeat = Number($('diskRepeatInput').value || '1');
            for (let i = 0; i < repeat; i++) {
                state.definition.segments.push({ type: 'disk', kind: 'digit' });
            }
            markDirty();
            closeDrawer();
            renderSegmentTable();
            return;
        }

        const seg = kind === 'custom'
            ? { type: 'disk', kind: 'custom', symbols: [...state.customSymbols] }
            : { type: 'disk', kind };

        saveSegmentFromDrawer(seg);
    });

    function saveSegmentFromDrawer(seg) {
        if (state.editingIndex >= 0) {
            state.definition.segments[state.editingIndex] = seg;
        } else {
            state.definition.segments.push(seg);
        }
        markDirty();
        closeDrawer();
        renderSegmentTable();
    }

    // ---------- Step 3: Counting Rules (UI-06) ----------
    $('wizPeriod').value = state.definition.period || '';
    $('wizStart').value = state.definition.start || '';

    function syncStep3Inputs() {
        const p = $('wizPeriod').value;
        state.definition.period = p === '' ? null : p;
        const st = $('wizStart').value.trim();
        state.definition.start = st === '' ? null : st;
    }

    $('wizPeriod').addEventListener('change', () => { syncStep3Inputs(); markDirty(); renderRuleSummary(); });
    $('wizStart').addEventListener('input', () => { syncStep3Inputs(); markDirty(); renderRuleSummary(); });

    function renderSplitCheckboxes() {
        const container = $('splitFieldsContainer');
        const fields = [];
        const seen = new Set();
        state.definition.segments.forEach(s => {
            if (s.type === 'field' && !seen.has(s.source)) {
                seen.add(s.source);
                fields.push(s);
            }
        });

        if (!fields.length) {
            container.innerHTML = '<div class="help-text">目前格式尚未包含欄位片段，全發號機共用同一計數序列。</div>';
            return;
        }

        container.innerHTML = fields.map(f => `
            <label style="display: flex; align-items: center; gap: 8px; cursor: pointer;">
                <input type="checkbox" data-inkey-src="${escapeHtml(f.source)}" ${f.inKey ? 'checked' : ''} />
                <span><strong>${escapeHtml(sourceDisplayName(f.source))}</strong>（${f.inKey ? '依此識別值各自從起始值計數' : '僅顯示於編號，不另分計數'}）</span>
            </label>
        `).join('');

        container.querySelectorAll('input[data-inkey-src]').forEach(cb => {
            cb.addEventListener('change', () => {
                const src = cb.dataset.inkeySrc;
                state.definition.segments.forEach(s => {
                    if (s.type === 'field' && s.source === src) s.inKey = cb.checked;
                });
                markDirty();
                renderSplitCheckboxes();
                renderRuleSummary();
            });
        });
    }

    function renderRuleSummary() {
        const periodTextMap = { '': '依日期自動判定', none: '累計不重編', year: '每年重編', month: '每月重編', day: '每日重編' };
        const pText = periodTextMap[state.definition.period || ''] || state.definition.period;
        const splitNames = [...new Set(state.definition.segments.filter(s => s.type === 'field' && s.inKey).map(s => sourceDisplayName(s.source)))];
        const splitText = splitNames.length ? `${splitNames.join('、')} 各自獨立計數` : '不依欄位切分';
        $('ruleSummaryBanner').textContent = `${pText}，${splitText}。`;
    }

    // ---------- Step 4: Validate, Inline Fix, Impact, Save (UI-08, UI-09, UI-10, UI-12) ----------
    $('revalidateBtn').addEventListener('click', runValidation);
    $('impactConfirmCheckbox').addEventListener('change', refreshSaveButtonState);

    function refreshSaveButtonState() {
        const v = state.lastValidation;
        if (!v || !v.isValid) {
            $('openSaveConfirmBtn').disabled = true;
            return;
        }
        const needImpactCheck = v.impact && v.impact.hasPrevious && v.impact.willSwitchCounterSequence;
        $('openSaveConfirmBtn').disabled = needImpactCheck ? !$('impactConfirmCheckbox').checked : false;
    }

    async function runValidation() {
        syncStep1Inputs();
        syncStep3Inputs();

        $('validationStatusBadge').innerHTML = '<span class="badge badge-inherited">驗證中...</span>';
        const res = await fetch('/api/dispensers/validate', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                definition: state.definition,
                originalName: state.originalName
            })
        });

        const data = await res.json();
        state.lastValidation = data;

        if (!data.isValid) {
            $('validationStatusBadge').innerHTML = '<span class="badge" style="background:#fdecea;color:#c62828;">驗證未通過</span>';
            $('validationSuccessPanel').classList.add('hidden');
            $('impactPanel').classList.add('hidden');
            $('validationErrorPanel').classList.remove('hidden');

            $('validationErrorCountTitle').textContent = `發現 ${data.messages.length} 個問題，請修正後再驗證：`;
            $('validationErrorList').innerHTML = data.messages.map(m => `<li>${escapeHtml(m)}</li>`).join('');
            renderInlineFixes(data.errors || []);
            refreshSaveButtonState();
            return;
        }

        $('validationStatusBadge').innerHTML = '<span class="badge badge-own">格式驗證通過</span>';
        $('validationErrorPanel').classList.add('hidden');
        $('validationSuccessPanel').classList.remove('hidden');

        const samples = data.samples || [];
        $('sampleListContainer').innerHTML = samples.map((s, idx) =>
            idx === 0
                ? `<div class="sample-code-hero">${escapeHtml(s)}</div>`
                : `<div class="sample-code-sub">${escapeHtml(s)}</div>`
        ).join('');

        const capFmt = data.capacity != null ? Number(data.capacity).toLocaleString() : '—';
        const remFmt = data.remainingCapacity != null ? Number(data.remainingCapacity).toLocaleString() : '—';
        $('capacitySummaryText').textContent = `${data.periodLabel} · 單期單鍵總容量 ${capFmt} 組（自此起始值剩餘 ${remFmt} 次）。`;

        if (data.impact && data.impact.hasPrevious) {
            const imp = data.impact;
            $('impactPanel').classList.remove('hidden');
            $('impactTableBody').innerHTML = `
                <tr><td>計數盤</td><td class="mono">${escapeHtml(imp.previousDiskSummary)}</td><td class="mono">${escapeHtml(imp.newDiskSummary)}</td></tr>
                <tr><td>重編期間</td><td>${escapeHtml(imp.previousPeriodLabel)}</td><td>${escapeHtml(imp.newPeriodLabel)}</td></tr>
                <tr><td>分開計數欄位</td><td>${escapeHtml(imp.previousSplitFieldsLabel)}</td><td>${escapeHtml(imp.newSplitFieldsLabel)}</td></tr>
                <tr><td>計數起始值</td><td class="mono">${escapeHtml(imp.previousStart)}</td><td class="mono">${escapeHtml(imp.newStart)}</td></tr>
                <tr><td>計數結構影響</td><td>原序列</td><td><strong>${imp.willSwitchCounterSequence ? '切換到另一條新計數序列' : '延續原計數序列'}</strong></td></tr>
            `;
            $('impactConfirmCheckbox').checked = false;
            $('impactSwitchWarning').classList.toggle('hidden', !imp.willSwitchCounterSequence);
        } else {
            $('impactPanel').classList.add('hidden');
        }

        refreshSaveButtonState();
    }

    function renderInlineFixes(errors) {
        const container = $('inlineFixesContainer');
        const codes = new Set(errors.map(e => e.code));
        const blocks = [];

        if (codes.has('dispenser.name.required') || codes.has('dispenser.name.too_long') || codes.has('dispenser.name.invalid_chars')) {
            blocks.push(`
                <div class="form-group">
                    <label for="fixNameInput">識別碼修正</label>
                    <input id="fixNameInput" class="form-control mono is-invalid" value="${escapeHtml(state.definition.name)}" ${state.mode !== 'create' ? 'readonly' : ''} />
                </div>`);
        }

        const dateSegIdx = state.definition.segments.findIndex(s => s.type === 'date');
        if (dateSegIdx >= 0 && (codes.has('segment.date.format_invalid') || codes.has('segment.date.hierarchy_incomplete') || codes.has('segment.period.finer_than_date'))) {
            blocks.push(`
                <div class="form-group">
                    <label for="fixDateInput">日期格式修正（目前期間：${escapeHtml($('wizPeriod').selectedOptions[0].text)}）</label>
                    <input id="fixDateInput" class="form-control mono is-invalid" value="${escapeHtml(state.definition.segments[dateSegIdx].format)}" data-date-idx="${dateSegIdx}" />
                    <div class="error-text">每日重編需同時顯示年、月、日（如 yyyyMMdd）。</div>
                </div>`);
        }

        if (codes.has('dispenser.start.invalid')) {
            blocks.push(`
                <div class="form-group">
                    <label for="fixStartInput">計數起始值修正</label>
                    <input id="fixStartInput" class="form-control mono is-invalid" value="${escapeHtml(state.definition.start || '')}" />
                    <div class="error-text">起始值只填寫計數盤內容，不含日期與固定文字。</div>
                </div>`);
        }

        container.innerHTML = blocks.join('');

        const fixName = $('fixNameInput');
        if (fixName) fixName.addEventListener('input', () => {
            $('wizName').value = fixName.value;
            state.definition.name = fixName.value.trim();
            markDirty();
        });

        const fixDate = $('fixDateInput');
        if (fixDate) fixDate.addEventListener('input', () => {
            const idx = Number(fixDate.dataset.dateIdx);
            state.definition.segments[idx].format = fixDate.value.trim();
            markDirty();
        });

        const fixStart = $('fixStartInput');
        if (fixStart) fixStart.addEventListener('input', () => {
            $('wizStart').value = fixStart.value;
            state.definition.start = fixStart.value.trim() || null;
            markDirty();
        });
    }

    // ---------- Save Modal (UI-10) ----------
    $('openSaveConfirmBtn').addEventListener('click', () => {
        syncStep1Inputs();
        syncStep3Inputs();
        const splitNames = [...new Set(state.definition.segments.filter(s => s.type === 'field' && s.inKey).map(s => sourceDisplayName(s.source)))];
        $('saveConfirmSummary').innerHTML = `
            <div><strong>識別碼：</strong><span class="mono">${escapeHtml(state.definition.name)}</span></div>
            <div><strong>顯示名稱：</strong>${escapeHtml(state.definition.displayName || state.definition.name)}</div>
            <div><strong>規則：</strong>${escapeHtml((state.lastValidation && state.lastValidation.periodLabel) || '')}，${splitNames.length ? escapeHtml(splitNames.join('、')) + ' 分開計數' : '統一計數'}，起始值 <span class="mono">${escapeHtml(state.definition.start || '第 1 號')}</span></div>
        `;
        $('saveConfirmModal').classList.add('open');
    });

    $('cancelSaveBtn').addEventListener('click', () => {
        $('saveConfirmModal').classList.remove('open');
    });

    $('confirmSaveBtn').addEventListener('click', async () => {
        const btn = $('confirmSaveBtn');
        const cancelBtn = $('cancelSaveBtn');
        btn.disabled = true;
        cancelBtn.disabled = true;
        btn.textContent = '儲存中…';

        try {
            const res = await fetch('/api/dispensers/save', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(state.definition)
            });
            const data = await res.json();
            if (res.ok && data.redirectUrl) {
                state.isDirty = false;
                window.location.href = data.redirectUrl;
                return;
            }
            $('saveConfirmModal').classList.remove('open');
            await runValidation();
        } finally {
            btn.disabled = false;
            cancelBtn.disabled = false;
            btn.textContent = '確認儲存';
        }
    });

    // ---------- Unsaved Leave Guard (UI-17) ----------
    function promptLeave(targetUrl) {
        if (!state.isDirty) {
            window.location.href = targetUrl;
            return;
        }
        state.pendingLeaveUrl = targetUrl;
        $('leaveConfirmModal').classList.add('open');
    }

    document.querySelectorAll('.js-leave-wizard').forEach(btn => {
        btn.addEventListener('click', () => promptLeave('/Dispensers'));
    });

    document.querySelectorAll('a.nav-link, a.brand, .breadcrumb a').forEach(link => {
        link.addEventListener('click', (e) => {
            if (state.isDirty) {
                e.preventDefault();
                promptLeave(link.getAttribute('href'));
            }
        });
    });

    $('continueEditingBtn').addEventListener('click', () => {
        $('leaveConfirmModal').classList.remove('open');
    });
    $('discardChangesBtn').addEventListener('click', () => {
        state.isDirty = false;
        window.location.href = state.pendingLeaveUrl || '/Dispensers';
    });

    window.addEventListener('beforeunload', (e) => {
        if (state.isDirty) {
            e.preventDefault();
        }
    });

    loadCatalog().then(() => {
        renderSegmentTable();
        updateSketchPreview();
    });
})();
