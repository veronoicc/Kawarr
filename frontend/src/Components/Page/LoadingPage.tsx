import React from 'react';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import LoadingMessage from 'Components/Loading/LoadingMessage';
import styles from './LoadingPage.module.css';

const kawarrLogo = `${window.Sonarr.urlBase}/Content/Images/logo.svg`;

function LoadingPage() {
  return (
    <div className={styles.page}>
      <img className={styles.logoFull} src={kawarrLogo} />
      <LoadingMessage />
      <LoadingIndicator />
    </div>
  );
}

export default LoadingPage;
