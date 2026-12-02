(() => {
 const toggle=document.getElementById('themeToggle');
 if(localStorage.getItem('mdms-theme')==='dark') document.body.classList.add('dark');
 toggle?.addEventListener('click',()=>{document.body.classList.toggle('dark');localStorage.setItem('mdms-theme',document.body.classList.contains('dark')?'dark':'light');});
 document.getElementById('menuToggle')?.addEventListener('click',()=>document.getElementById('sidebar')?.classList.toggle('open'));
 const ranges=document.querySelectorAll('[data-range]');
 ranges.forEach(btn=>btn.addEventListener('click',()=>{ranges.forEach(x=>x.classList.remove('selected'));btn.classList.add('selected'); if(window.mdmsChartInstance){const r=btn.dataset.range; const sets={week:{labels:['Mon','Tue','Wed','Thu','Fri','Sat','Sun'],values:[920,1120,980,1380,1260,840,760]},month:{labels:['Wk 1','Wk 2','Wk 3','Wk 4','Wk 5'],values:[6200,7100,6800,8200,5900]},year:{labels:['Jan','Feb','Mar','Apr','May','Jun','Jul','Aug','Sep','Oct','Nov','Dec'],values:[18,20,17,22,24,21,25,23,27,26,29,31]}}[r];window.mdmsChartInstance.data.labels=sets.labels;window.mdmsChartInstance.data.datasets[0].data=sets.values;window.mdmsChartInstance.update();}}));
})();
window.mdmsCharts=({labels,values,secondaryLabels,secondaryValues})=>{
 const ctx=document.getElementById('consumptionChart'); if(!ctx)return;
 window.mdmsChartInstance=new Chart(ctx,{type:'line',data:{labels,datasets:[{label:'Consumption',data:values,borderColor:'#2b9d91',backgroundColor:'rgba(43,157,145,.12)',fill:true,tension:.38,borderWidth:2.5,pointRadius:3,pointBackgroundColor:'#fff',pointBorderColor:'#2b9d91'}]},options:{responsive:true,maintainAspectRatio:false,plugins:{legend:{display:false}},scales:{y:{beginAtZero:true,grid:{color:'rgba(120,140,160,.13)'},ticks:{color:'#84909d'}},x:{grid:{display:false},ticks:{color:'#84909d'}}}}});
 const donut=document.getElementById('statusChart');if(donut)new Chart(donut,{type:'doughnut',data:{labels:secondaryLabels,datasets:[{data:secondaryValues,backgroundColor:['#2b9d91','#e9ad55','#e47777'],borderWidth:0,hoverOffset:4}]},options:{cutout:'76%',plugins:{legend:{display:false}},maintainAspectRatio:false}});
};
window.mdmsReportChart=()=>{
 const c=document.getElementById('reportChart');if(!c)return;
 new Chart(c,{type:'bar',data:{labels:['North','South','East','West'],datasets:[{label:'Current period',data:[18200,14500,12800,9700],backgroundColor:'#2b9d91',borderRadius:6},{label:'Previous period',data:[16400,15200,11900,10200],backgroundColor:'#cbd9dc',borderRadius:6}]},options:{responsive:true,maintainAspectRatio:false,plugins:{legend:{position:'bottom',labels:{usePointStyle:true,boxWidth:8}}},scales:{y:{beginAtZero:true,grid:{color:'rgba(120,140,160,.13)'}},x:{grid:{display:false}}}}});
};
