// 依下拉選單的值顯示 / 隱藏區塊。
// 用法：<select data-toggles="#目標" data-show-when="值1,值2">，選到其中一個值時顯示目標，否則隱藏。
// 例：設備表單的「Home Assistant 實體」只在資料來源為 Home Assistant 時出現；
//     「LAN 設定」只在類型為路由器 / 數據機時出現。
document.querySelectorAll('select[data-toggles]').forEach(select => {
    const target = document.querySelector(select.dataset.toggles);
    if (!target) return;

    const showWhen = select.dataset.showWhen.split(',');
    const update = () => { target.hidden = !showWhen.includes(select.value); };
    select.addEventListener('change', update);
    update();
});
