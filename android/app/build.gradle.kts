plugins { id("com.android.application"); id("org.jetbrains.kotlin.android") }
android {
    namespace = "tr.omnex.deck"
    compileSdk = 35
    defaultConfig { applicationId = "tr.omnex.deck"; minSdk = 24; targetSdk = 35; versionCode = 10; versionName = "0.8.1" }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
    buildTypes { release { isMinifyEnabled = false } }
}
kotlin { compilerOptions { jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17) } }
dependencies { testImplementation("junit:junit:4.13.2") }

