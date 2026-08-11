<script setup lang="ts">
const currentYear = new Date().getFullYear()
</script>

<template>
  <footer class="site-footer" aria-label="网站版权信息">
    <div class="site-footer-inner">
      <p>© {{ currentYear }} 明序教务 · 版权所有</p>
      <span class="footer-note">教务管理与学业服务平台</span>
    </div>
  </footer>
</template>

<style scoped>
.site-footer {
  position: relative;
  z-index: 1;
  border-top: 1px solid rgba(255, 255, 255, .1);
  color: #d9e0f2;
  background:
    linear-gradient(90deg, rgba(255, 255, 255, .025) 1px, transparent 1px),
    linear-gradient(112deg, #152550 0%, #1d326c 72%, #176a70 130%);
  background-size: 28px 28px, auto;
}

.site-footer-inner {
  min-height: 58px;
  max-width: 1540px;
  margin: 0 auto;
  padding: 11px 32px;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 20px;
}

.site-footer p {
  margin: 0;
  font-size: 12px;
  letter-spacing: .04em;
}

.footer-note { color: #aeb9d8; font-size: 11px; }

@media (max-width: 600px) {
  .site-footer-inner {
    min-height: 72px;
    padding: 10px 14px;
    align-items: flex-start;
    flex-direction: column;
    justify-content: center;
    gap: 7px;
  }

  .footer-note { font-size: 10px; }
}
</style>
