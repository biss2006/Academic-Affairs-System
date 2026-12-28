import { onMounted, onUnmounted } from 'vue'
import * as echarts from 'echarts/core'
import { BarChart, LineChart, PieChart } from 'echarts/charts'
import { GridComponent, LegendComponent, TitleComponent, TooltipComponent } from 'echarts/components'
import { CanvasRenderer } from 'echarts/renderers'

echarts.use([BarChart, LineChart, PieChart, TitleComponent, TooltipComponent, LegendComponent, GridComponent, CanvasRenderer])

export function useStatisticsCharts() {
  const chartMap = new Map<string, echarts.ECharts>()
  function setChart(key: string, inst: echarts.ECharts) {
    chartMap.get(key)?.dispose()
    chartMap.set(key, inst)
  }
  function disposeCharts(prefix: string) {
    for (const [k, v] of chartMap) { if (k.startsWith(prefix)) { v.dispose(); chartMap.delete(k) } }
  }

  function ensureDom(id: string): HTMLElement | null {
    return document.getElementById(id)
  }

  function renderPie(chartKey: string, domId: string, data: { name: string; value: number }[], title: string) {
    const dom = ensureDom(domId)
    if (!dom) return
    const inst = echarts.init(dom)
    inst.setOption({
      title: { text: title, left: 'center', textStyle: { fontSize: 14 } },
      tooltip: { trigger: 'item', formatter: '{b}: {c} ({d}%)' },
      legend: { bottom: 0, type: 'scroll' },
      series: [{ type: 'pie', radius: ['35%', '65%'], center: ['50%', '55%'], data, label: { formatter: '{b}\n{d}%' } }]
    })
    setChart(chartKey, inst)
  }

  function renderBar(chartKey: string, domId: string, categories: string[], values: number[], title: string) {
    const dom = ensureDom(domId)
    if (!dom) return
    const inst = echarts.init(dom)
    inst.setOption({
      title: { text: title, left: 'center', textStyle: { fontSize: 14 } },
      tooltip: { trigger: 'axis' },
      grid: { left: '3%', right: '4%', bottom: '12%', containLabel: true },
      xAxis: { type: 'category', data: categories, axisLabel: { rotate: 30, fontSize: 11 } },
      yAxis: { type: 'value' },
      series: [{ type: 'bar', data: values, itemStyle: { color: '#409EFF' } }]
    })
    setChart(chartKey, inst)
  }

  function renderBarHorizontal(chartKey: string, domId: string, categories: string[], values: number[], title: string) {
    const dom = ensureDom(domId)
    if (!dom) return
    const inst = echarts.init(dom)
    inst.setOption({
      title: { text: title, left: 'center', textStyle: { fontSize: 14 } },
      tooltip: { trigger: 'axis' },
      grid: { left: '3%', right: '4%', bottom: '3%', containLabel: true },
      xAxis: { type: 'value' },
      yAxis: { type: 'category', data: categories.reverse(), axisLabel: { fontSize: 11 } },
      series: [{ type: 'bar', data: values.reverse(), itemStyle: { color: '#67C23A' } }]
    })
    setChart(chartKey, inst)
  }

  function renderLine(chartKey: string, domId: string, categories: string[], values: number[], title: string) {
    const dom = ensureDom(domId)
    if (!dom) return
    const inst = echarts.init(dom)
    inst.setOption({
      title: { text: title, left: 'center', textStyle: { fontSize: 14 } },
      tooltip: { trigger: 'axis' },
      grid: { left: '3%', right: '4%', bottom: '12%', containLabel: true },
      xAxis: { type: 'category', data: categories, axisLabel: { rotate: 30, fontSize: 11 } },
      yAxis: { type: 'value' },
      series: [{ type: 'line', data: values, smooth: true, itemStyle: { color: '#E6A23C' }, areaStyle: { color: 'rgba(230,162,60,0.15)' } }]
    })
    setChart(chartKey, inst)
  }

  function resize() {
    for (const chart of chartMap.values()) chart.resize()
  }

  onMounted(() => window.addEventListener('resize', resize))
  onUnmounted(() => {
    window.removeEventListener('resize', resize)
    disposeCharts('')
  })

  return { disposeCharts, renderPie, renderBar, renderBarHorizontal, renderLine }
}
