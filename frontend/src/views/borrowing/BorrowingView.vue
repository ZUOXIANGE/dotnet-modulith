<template>
  <div class="page-container">
    <div class="page-header">
      <span>借还管理</span>
      <n-button type="primary" v-if="hasPermission('borrowing.borrow')" @click="showBorrowDialog = true">借阅图书</n-button>
    </div>

    <n-space vertical :size="16">
      <n-card>
        <n-space>
          <n-input v-model:value="keyword" placeholder="搜索书名/读者姓名" clearable style="width: 240px" @keyup.enter="search" />
          <n-select v-model:value="statusFilter" placeholder="状态筛选" clearable :options="statusOptions" style="width: 140px" />
          <n-button type="primary" @click="search">搜索</n-button>
        </n-space>
      </n-card>

      <n-card>
        <n-data-table :columns="columns" :data="borrowings" :loading="loading" :pagination="pagination" remote />
      </n-card>
    </n-space>

    <n-modal v-model:show="showBorrowDialog" title="借阅图书" preset="card" style="width: 480px" :mask-closable="false">
      <n-form ref="borrowFormRef" :model="borrowForm" :rules="borrowRules" label-placement="left" label-width="90">
        <n-form-item label="图书" path="bookId">
          <SelectorPopup
            v-model="borrowForm.bookId"
            title="选择图书"
            placeholder="请选择图书"
            search-placeholder="搜索图书名称或ISBN"
            api-url="/books"
            :columns="bookColumns"
            display-field="title"
            :label-formatter="(b: any) => `${b.title} (${b.isbn})`"
            :filter-fn="(b: any) => b.availableCopies > 0"
          />
        </n-form-item>
        <n-form-item label="读者" path="memberId">
          <SelectorPopup
            v-model="borrowForm.memberId"
            title="选择读者"
            placeholder="请选择读者"
            search-placeholder="搜索读者姓名或电话"
            api-url="/members"
            :columns="memberColumns"
            display-field="name"
            :label-formatter="(m: any) => `${m.name} (${m.phone})`"
          />
        </n-form-item>
        <n-form-item label="借阅天数" path="borrowDays">
          <n-input-number v-model:value="borrowForm.borrowDays" :min="1" :max="60" style="width: 100%" />
        </n-form-item>
      </n-form>
      <template #footer>
        <n-space justify="end">
          <n-button @click="showBorrowDialog = false">取消</n-button>
          <n-button type="primary" :loading="submitting" @click="handleBorrow">确认借阅</n-button>
        </n-space>
      </template>
    </n-modal>

    <DetailDrawer v-model:show="showDetailDrawer" title="借阅详情" :loading="detailLoading" :fields="detailFields" />
  </div>
</template>

<script setup lang="ts">
import { ref, reactive, onMounted, h } from 'vue'
import { useMessage, useDialog, type FormInst, type FormRules, type DataTableColumns, NButton, NSpace, NTag } from 'naive-ui'
import { api } from '@/utils/api'
import { resolveCodeMessage } from '@/utils/apiCodes'
import { usePermission } from '@/composables/usePermission'
import SelectorPopup from '@/components/SelectorPopup.vue'
import DetailDrawer, { type DetailField } from '@/components/DetailDrawer.vue'

interface BorrowingItem {
  id: string
  bookId: string
  bookTitle: string
  memberId: string
  memberName: string
  borrowDate: string
  dueDate: string
  returnDate: string | null
  status: string
  renewalCount: number
  createdAt: string
}

const message = useMessage()
const dialog = useDialog()
const { hasPermission } = usePermission()
const loading = ref(false)
const submitting = ref(false)
const showBorrowDialog = ref(false)
const showDetailDrawer = ref(false)
const detailLoading = ref(false)
const detailFields = ref<DetailField[]>([])
const borrowFormRef = ref<FormInst | null>(null)

const keyword = ref('')
const statusFilter = ref<string | null>(null)
const statusOptions = [
  { label: '借阅中', value: 'Borrowed' },
  { label: '已归还', value: 'Returned' },
  { label: '已逾期', value: 'Overdue' },
  { label: '丢失', value: 'Lost' }
]

const borrowings = ref<BorrowingItem[]>([])
const pagination = reactive({
  page: 1,
  pageSize: 20,
  itemCount: 0,
  showSizePicker: true,
  pageSizes: [10, 20, 50],
  prefix: ({ itemCount }: { itemCount: number | undefined }) => `共 ${itemCount} 条`,
  onChange: (page: number) => {
    pagination.page = page
    fetchBorrowings()
  },
  onUpdatePageSize: (pageSize: number) => {
    pagination.pageSize = pageSize
    pagination.page = 1
    fetchBorrowings()
  }
})

const statusTagMap: Record<string, { type: 'info' | 'success' | 'warning' | 'error'; label: string }> = {
  Borrowed: { type: 'info', label: '借阅中' },
  Returned: { type: 'success', label: '已归还' },
  Overdue: { type: 'warning', label: '已逾期' },
  Lost: { type: 'error', label: '丢失' }
}

const columns: DataTableColumns<BorrowingItem> = [
  { title: '图书', key: 'bookTitle', width: 200 },
  { title: '读者', key: 'memberName', width: 120 },
  { title: '借阅日期', key: 'borrowDate', width: 110 },
  { title: '应还日期', key: 'dueDate', width: 110 },
  {
    title: '状态',
    key: 'status',
    width: 90,
    render(row) {
      const tag = statusTagMap[row.status]
      return h(NTag, { type: tag?.type ?? 'default', size: 'small' }, { default: () => tag?.label ?? row.status })
    }
  },
  { title: '续借次数', key: 'renewalCount', width: 80 },
  {
    title: '操作',
    key: 'actions',
    width: 240,
    render(row) {
      const buttons = [
        h(NButton, { size: 'small', onClick: () => showDetail(row) }, { default: () => '详情' })
      ]
      if (hasPermission('borrowing.borrow') && (row.status === 'Borrowed' || row.status === 'Overdue')) {
        buttons.push(
          h(NButton, { size: 'small', type: 'success', onClick: () => handleReturn(row) }, { default: () => '归还' }),
          h(NButton, { size: 'small', type: 'warning', onClick: () => handleRenew(row) }, { default: () => '续借' }),
          h(NButton, { size: 'small', type: 'error', onClick: () => handleMarkLost(row) }, { default: () => '丢失' })
        )
      }
      return h(NSpace, {}, { default: () => buttons })
    }
  }
]

const borrowForm = reactive({
  bookId: null as string | null,
  memberId: null as string | null,
  borrowDays: 30
})

const borrowRules: FormRules = {
  bookId: [{ required: true, message: '请选择图书', trigger: 'blur' }],
  memberId: [{ required: true, message: '请选择读者', trigger: 'blur' }],
  borrowDays: [
    {
      validator: (_rule, value: unknown) => {
        if (value === null || value === undefined || value === '') {
          return new Error('请输入借阅天数')
        }
        const num = Number(value)
        if (!Number.isFinite(num) || num < 1 || num > 60) {
          return new Error('借阅天数 1-60')
        }
        return true
      },
      trigger: ['blur', 'change']
    }
  ]
}

const bookColumns: DataTableColumns<any> = [
  { title: '书名', key: 'title', width: 200 },
  { title: 'ISBN', key: 'isbn', width: 140 },
  { title: '可借数量', key: 'availableCopies', width: 80 }
]

const memberColumns: DataTableColumns<any> = [
  { title: '姓名', key: 'name', width: 120 },
  { title: '电话', key: 'phone', width: 140 }
]

async function fetchBorrowings() {
  loading.value = true
  try {
    const params = new URLSearchParams()
    if (keyword.value) params.set('keyword', keyword.value)
    if (statusFilter.value) params.set('status', statusFilter.value)
    params.set('page', String(pagination.page))
    params.set('pageSize', String(pagination.pageSize))

    const res = await api.get<{ items: BorrowingItem[]; total: number }>(`/borrowings?${params.toString()}`)
    if (res.code === 200 && res.data) {
      borrowings.value = res.data.items
      pagination.itemCount = res.data.total
    }
  } catch {
    message.error('获取借阅列表失败')
  } finally {
    loading.value = false
  }
}

function search() {
  pagination.page = 1
  fetchBorrowings()
}

async function showDetail(row: BorrowingItem) {
  showDetailDrawer.value = true
  detailLoading.value = true
  detailFields.value = []
  try {
    const res = await api.get<any>(`/borrowings/${row.id}`)
    if (res.code === 200 && res.data) {
      const d = res.data
      detailFields.value = [
        { label: '图书', value: d.bookTitle },
        { label: '读者', value: d.memberName },
        { label: '借阅日期', value: d.borrowDate },
        { label: '应还日期', value: d.dueDate },
        { label: '归还日期', value: d.returnDate },
        { label: '状态', value: statusTagMap[d.status]?.label ?? d.status },
        { label: '续借次数', value: d.renewalCount },
        { label: '备注', value: d.notes },
        { label: '创建时间', value: d.createdAt },
        { label: '更新时间', value: d.updatedAt }
      ]
    }
  } catch {
    message.error('获取详情失败')
  } finally {
    detailLoading.value = false
  }
}

async function handleBorrow() {
  try {
    await borrowFormRef.value?.validate()
  } catch (errors) {
    console.log('表单验证失败:', errors)
    return
  }

  submitting.value = true
  try {
    const res = await api.post('/borrowings/borrow', {
      bookId: borrowForm.bookId,
      memberId: borrowForm.memberId,
      borrowDays: borrowForm.borrowDays
    })
    if (res.code === 200) {
      message.success('借阅成功')
      showBorrowDialog.value = false
      borrowForm.bookId = null
      borrowForm.memberId = null
      borrowForm.borrowDays = 30
      fetchBorrowings()
    } else {
      message.error(resolveCodeMessage(res.code, res.msg))
    }
  } catch {
    message.error('网络错误')
  } finally {
    submitting.value = false
  }
}

async function handleReturn(row: BorrowingItem) {
  dialog.warning({
    title: '确认归还',
    content: `确定归还《${row.bookTitle}》吗？`,
    positiveText: '确认',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        const res = await api.post(`/borrowings/${row.id}/return`, {})
        if (res.code === 200) {
          message.success('归还成功')
          fetchBorrowings()
        } else {
          message.error(resolveCodeMessage(res.code, res.msg))
        }
      } catch {
        message.error('网络错误')
      }
    }
  })
}

async function handleRenew(row: BorrowingItem) {
  dialog.warning({
    title: '确认续借',
    content: `确定续借《${row.bookTitle}》吗？续借天数与次数上限由系统配置决定`,
    positiveText: '确认',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        const res = await api.post(`/borrowings/${row.id}/renew`)
        if (res.code === 200) {
          message.success('续借成功')
          fetchBorrowings()
        } else {
          message.error(resolveCodeMessage(res.code, res.msg))
        }
      } catch {
        message.error('网络错误')
      }
    }
  })
}

async function handleMarkLost(row: BorrowingItem) {
  dialog.warning({
    title: '标记丢失',
    content: `确定将《${row.bookTitle}》标记为丢失吗？`,
    positiveText: '确认',
    negativeText: '取消',
    onPositiveClick: async () => {
      try {
        const res = await api.post(`/borrowings/${row.id}/lost`)
        if (res.code === 200) {
          message.success('已标记丢失')
          fetchBorrowings()
        } else {
          message.error(resolveCodeMessage(res.code, res.msg))
        }
      } catch {
        message.error('网络错误')
      }
    }
  })
}

onMounted(() => {
  fetchBorrowings()
})
</script>
