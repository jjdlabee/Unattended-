plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
}

android {
    namespace = "com.unattended.guard"
    compileSdk = 34

    defaultConfig {
        applicationId = "com.unattended.guard"
        minSdk = 28          // needed for the lock-screen action
        targetSdk = 34
        versionCode = 3
        versionName = "1.2"
    }

    // Release signing comes from environment variables (set by the GitHub workflow from repo secrets).
    // Without them the release build falls back to the debug key, which still installs fine.
    val ks = System.getenv("GUARD_KEYSTORE")
    signingConfigs {
        if (ks != null && file(ks).exists()) {
            create("release") {
                storeFile = file(ks)
                storePassword = System.getenv("GUARD_KEYSTORE_PASSWORD")
                keyAlias = System.getenv("GUARD_KEY_ALIAS")
                keyPassword = System.getenv("GUARD_KEY_PASSWORD")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            signingConfig = signingConfigs.findByName("release") ?: signingConfigs.getByName("debug")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    kotlinOptions { jvmTarget = "17" }

    lint {
        abortOnError = false
        checkReleaseBuilds = false
    }
}

dependencies {
    implementation("androidx.core:core-ktx:1.13.1")
    implementation("androidx.appcompat:appcompat:1.7.0")
    implementation("androidx.activity:activity-ktx:1.9.2")
    implementation("com.google.android.material:material:1.12.0")
}
