import {defineConfig} from '@playwright/test';
export default defineConfig({testDir:'.',workers:2,timeout:140000,retries:0,use:{baseURL:'http://127.0.0.1:4173',launchOptions:{executablePath:'/usr/bin/chromium'},reducedMotion:'reduce'}});
