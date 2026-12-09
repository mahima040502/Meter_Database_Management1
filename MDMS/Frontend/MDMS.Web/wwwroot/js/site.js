(() => {
    const toggle = document.getElementById('themeToggle');
    if (localStorage.getItem('mdms-theme') === 'dark') document.body.classList.add('dark');
    toggle?.addEventListener('click', () => {
        document.body.classList.toggle('dark');
        localStorage.setItem('mdms-theme', document.body.classList.contains('dark') ? 'dark' : 'light');
    });
    document.getElementById('menuToggle')?.addEventListener('click', () =>
        document.getElementById('sidebar')?.classList.toggle('open'));

    // Disable submit button on valid form submission to prevent accidental duplicate requests.
    document.querySelectorAll('form').forEach(form => {
        form.addEventListener('submit', () => {
            const btn = form.querySelector('button[type="submit"]:not([data-no-disable])');
            if (btn && !btn.disabled) {
                setTimeout(() => { btn.disabled = true; btn.dataset.origText = btn.textContent; btn.textContent = 'Saving...'; }, 10);
            }
        });
    });

    // Live API-backed consumption period tabs (Day / Week / Month / Year)
    const ranges = document.querySelectorAll('[data-range]');
    ranges.forEach(btn => btn.addEventListener('click', async () => {
        const range = btn.dataset.range;
        ranges.forEach(x => x.classList.remove('selected'));
        btn.classList.add('selected');
        if (!window.mdmsChartInstance) return;

        try {
            const res = await fetch(`/analytics/series?period=${encodeURIComponent(range)}`, { headers: { 'Accept': 'application/json' } });
            if (!res.ok) return;
            const data = await res.json();
            window.mdmsChartInstance.data.labels = data.labels || [];
            window.mdmsChartInstance.data.datasets[0].data = data.values || [];
            window.mdmsChartInstance.update();
        } catch {
            // Keep existing series if transient error
        }
    }));

    // Shared header notifications unread badge + dropdown
    const badge = document.getElementById('notifBadge');
    const bellBtn = document.getElementById('notifToggle');
    const dropdown = document.getElementById('notifDropdown');
    const listEl = document.getElementById('notifDropdownList');
    const markAllBtn = document.getElementById('notifMarkAllBtn');

    async function refreshUnreadCount() {
        if (!badge) return;
        try {
            const res = await fetch('/notifications/unread-count');
            if (!res.ok) return;
            const data = await res.json();
            const count = Number(data.count || 0);
            badge.textContent = count > 99 ? '99+' : String(count);
            badge.style.display = count > 0 ? 'inline-block' : 'none';
        } catch { }
    }

    async function loadRecentNotifications() {
        if (!listEl) return;
        listEl.innerHTML = '<div class="muted" style="padding:10px">Loading...</div>';
        try {
            const res = await fetch('/notifications/recent');
            if (!res.ok) { listEl.innerHTML = '<div class="muted" style="padding:10px">Unable to load notifications.</div>'; return; }
            const items = await res.json();
            if (!Array.isArray(items) || items.length === 0) {
                listEl.innerHTML = '<div class="muted" style="padding:10px">No notifications found.</div>';
                return;
            }
            listEl.innerHTML = '';
            items.slice(0, 6).forEach(item => {
                const row = document.createElement('div');
                row.className = `notif-item ${item.isRead ? '' : 'unread'}`;
                const left = document.createElement('div');
                const title = document.createElement('b');
                title.textContent = item.type || 'Notice';
                const msg = document.createElement('div');
                msg.textContent = item.message || '';
                msg.style.marginTop = '3px';
                const time = document.createElement('small');
                time.className = 'muted';
                time.textContent = item.timestamp ? new Date(item.timestamp).toLocaleString() : '';
                left.appendChild(title);
                left.appendChild(msg);
                left.appendChild(time);
                row.appendChild(left);

                if (!item.isRead) {
                    const btn = document.createElement('button');
                    btn.type = 'button';
                    btn.className = 'btn-sm';
                    btn.textContent = 'Read';
                    btn.addEventListener('click', async (e) => {
                        e.stopPropagation();
                        await fetch(`/notifications/${item.id}/read`, { method: 'POST' });
                        await refreshUnreadCount();
                        await loadRecentNotifications();
                    });
                    row.appendChild(btn);
                }
                listEl.appendChild(row);
            });
        } catch {
            listEl.innerHTML = '<div class="muted" style="padding:10px">Unable to load notifications.</div>';
        }
    }

    if (bellBtn && dropdown) {
        bellBtn.addEventListener('click', async (e) => {
            e.preventDefault();
            e.stopPropagation();
            dropdown.classList.toggle('open');
            if (dropdown.classList.contains('open'))
                await loadRecentNotifications();
        });
        document.addEventListener('click', (e) => {
            if (!dropdown.contains(e.target) && e.target !== bellBtn)
                dropdown.classList.remove('open');
        });
    }

    markAllBtn?.addEventListener('click', async () => {
        await fetch('/notifications/read-all', { method: 'POST' });
        await refreshUnreadCount();
        await loadRecentNotifications();
    });

    if (badge) refreshUnreadCount();
})();

window.mdmsCharts = ({ labels, values, secondaryLabels, secondaryValues, zoneLabels, zoneValues }) => {
    const ctx = document.getElementById('consumptionChart');
    if (ctx) {
        window.mdmsChartInstance = new Chart(ctx, {
            type: 'line',
            data: {
                labels,
                datasets: [{
                    label: 'Consumption (kWh)',
                    data: values,
                    borderColor: '#2b9d91',
                    backgroundColor: 'rgba(43,157,145,.12)',
                    fill: true,
                    tension: .35,
                    borderWidth: 2.5,
                    pointRadius: 3,
                    pointBackgroundColor: '#fff',
                    pointBorderColor: '#2b9d91'
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: { legend: { display: false } },
                scales: {
                    y: { beginAtZero: true, grid: { color: 'rgba(120,140,160,.13)' }, ticks: { color: '#84909d' } },
                    x: { grid: { display: false }, ticks: { color: '#84909d' } }
                }
            }
        });
    }

    const donut = document.getElementById('statusChart');
    if (donut) {
        new Chart(donut, {
            type: 'doughnut',
            data: {
                labels: secondaryLabels,
                datasets: [{
                    data: secondaryValues,
                    backgroundColor: ['#2b9d91', '#e9ad55', '#e47777'],
                    borderWidth: 0,
                    hoverOffset: 4
                }]
            },
            options: { cutout: '76%', plugins: { legend: { display: false } }, maintainAspectRatio: false }
        });
    }

    const zoneCanvas = document.getElementById('zoneComparisonDashChart');
    if (zoneCanvas && Array.isArray(zoneLabels) && zoneLabels.length > 0) {
        new Chart(zoneCanvas, {
            type: 'bar',
            data: {
                labels: zoneLabels,
                datasets: [{
                    label: 'Avg daily meter usage (kWh)',
                    data: zoneValues,
                    backgroundColor: '#2b9d91',
                    borderRadius: 6
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: { legend: { display: false } },
                scales: { y: { beginAtZero: true, grid: { color: 'rgba(120,140,160,.13)' } }, x: { grid: { display: false } } }
            }
        });
    }
};

window.mdmsZoneMap = async (containerId, googleApiKey) => {
    const el = document.getElementById(containerId);
    if (!el) return;

    let zones = [];
    try {
        const res = await fetch('/map/zones');
        if (!res.ok) {
            el.innerHTML = '<div style="padding:20px" class="muted">Unable to load zone map data.</div>';
            return;
        }
        zones = await res.json();
    } catch {
        el.innerHTML = '<div style="padding:20px" class="muted">Map API unavailable.</div>';
        return;
    }

    const valid = zones.filter(z => z.latitude != null && z.longitude != null);
    if (valid.length === 0) {
        el.innerHTML = '<div style="padding:20px" class="muted">No zones have coordinates configured.</div>';
        return;
    }

    const renderLeaflet = () => {
        if (typeof L === 'undefined') {
            el.innerHTML = '<div style="padding:20px" class="muted">Map library unavailable.</div>';
            return;
        }
        const map = L.map(el).setView([valid[0].latitude, valid[0].longitude], 11);
        L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 18,
            attribution: '&copy; OpenStreetMap contributors'
        }).addTo(map);

        const bounds = [];
        valid.forEach(z => {
            bounds.push([z.latitude, z.longitude]);
            const marker = L.marker([z.latitude, z.longitude]).addTo(map);
            const html = `<strong>${escapeHtml(z.name)}</strong><br/>`
                + `<small>${escapeHtml(z.location || '')}</small><br/>`
                + `Customers: <b>${z.customers}</b><br/>`
                + `Active meters: <b>${z.activeMeters}</b><br/>`
                + `Monthly consumption: <b>${Number(z.monthlyConsumption || 0).toFixed(2)} kWh</b><br/>`
                + `Critical alerts: <b>${z.criticalAlerts}</b>`;
            marker.bindPopup(html);
        });
        if (bounds.length > 1) map.fitBounds(bounds, { padding: [30, 30] });
    };

    if (googleApiKey && googleApiKey.trim().length > 0) {
        window.__initMdmsGoogleMap = () => {
            if (!window.google || !window.google.maps) { renderLeaflet(); return; }
            const map = new google.maps.Map(el, {
                center: { lat: valid[0].latitude, lng: valid[0].longitude },
                zoom: 11
            });
            const bounds = new google.maps.LatLngBounds();
            const info = new google.maps.InfoWindow();
            valid.forEach(z => {
                const pos = { lat: z.latitude, lng: z.longitude };
                bounds.extend(pos);
                const marker = new google.maps.Marker({ position: pos, map, title: z.name });
                marker.addListener('click', () => {
                    info.setContent(
                        `<div style="font-family:sans-serif;font-size:12px"><strong>${escapeHtml(z.name)}</strong><br/>`
                        + `Customers: <b>${z.customers}</b><br/>`
                        + `Active meters: <b>${z.activeMeters}</b><br/>`
                        + `Monthly consumption: <b>${Number(z.monthlyConsumption || 0).toFixed(2)} kWh</b><br/>`
                        + `Critical alerts: <b>${z.criticalAlerts}</b></div>`
                    );
                    info.open(map, marker);
                });
            });
            if (valid.length > 1) map.fitBounds(bounds);
        };
        const script = document.createElement('script');
        script.src = `https://maps.googleapis.com/maps/api/js?key=${encodeURIComponent(googleApiKey)}&callback=__initMdmsGoogleMap`;
        script.async = true;
        script.onerror = renderLeaflet;
        document.head.appendChild(script);
    } else {
        renderLeaflet();
    }
};

function escapeHtml(s) {
    return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
